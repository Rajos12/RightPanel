using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RightPanel
{
    // H.264 7.3.2.1 / Annex E. Only progressive 4:2:0 AVC from ShadowPlay.
    // Replace the conformance window and SAR. All timing, colour and HRD fields survive.
    internal sealed class ReplayAvc
    {
        private readonly string bits;
        private int pos;
        private static void Check(bool ok)
        {
            if (!ok) throw new InvalidDataException("Unsupported AVC sequence parameter set.");
        }
        private ReplayAvc(byte[] nal)
        {
            Check(nal.Length >= 5 && (nal[0] & 31) == 7);
            var buffer = new StringBuilder();
            int zeros = 0;
            foreach (byte value in nal)
            {
                if (zeros == 2 && value == 3) { zeros = 0; continue; }
                buffer.Append(Convert.ToString(value, 2).PadLeft(8, '0'));
                zeros = value == 0 ? zeros + 1 : 0;
            }
            bits = buffer.ToString().TrimEnd('0');
        }

        private int Read(int n)
        {
            Check(n >= 1 && n <= 24 && pos + n <= bits.Length);
            int start = pos;
            pos += n;
            return Convert.ToInt32(bits.Substring(start,n),2);
        }

        private int Ue()
        {
            int n = 0;
            while (Read(1) == 0) Check(++n <= 16);
            return (1 << n) - 1 + (n == 0 ? 0 : Read(n));
        }

        private static string Encode(int value)
        {
            string code = Convert.ToString(value+1,2);
            return new string('0',code.Length-1) + code;
        }

        private static byte[] Pack(string text)
        {
            var bytes = new List<byte>();
            text = text.PadRight((text.Length+7)/8*8,'0');
            int zeros = 0;
            for (int i=0;i<text.Length;i+=8)
            {
                byte value = Convert.ToByte(text.Substring(i,8),2);
                if (zeros == 2 && value <= 3) { bytes.Add(3); zeros = 0; }
                bytes.Add(value);
                zeros = value == 0 ? zeros+1 : 0;
            }
            return bytes.ToArray();
        }

        internal static byte[] Patch(byte[] nal, ReplayCrop crop)
        {
            return new ReplayAvc(nal).Rewrite(crop);
        }

        private byte[] Rewrite(ReplayCrop crop)
        {
            Read(8);
            int profile = Read(8);
            Check(profile == 66 || profile == 77 || profile == 100);
            Read(16); Ue();
            if (profile == 100)
            {
                Check(Ue() == 1 && Ue() == 0 && Ue() == 0);
                Read(1);
                Check(Read(1) == 0); // no custom scaling lists
            }
            Ue();
            int order = Ue();
            if (order == 0) Ue(); else Check(order == 2);
            Ue(); Read(1);
            int w = (Ue()+1)*16, h = (Ue()+1)*16;
            Check(Read(1) == 1);
            Read(1);
            string prefix = bits.Substring(0,pos);
            int l=0,r=0,t=0,b=0;
            if (Read(1) == 1) { l=Ue(); r=Ue(); t=Ue(); b=Ue(); }
            Check(w-2*(l+r)==crop.Width && h-2*(t+b)==crop.Height);
            // Require existing VUI, reject non-square input and repeat processing.
            Check(Read(1)==1);
            if (Read(1)==1)
            {
                int idc=Read(8);
                Check(idc==0 || idc==1 || (idc==255 && Read(16)==Read(16)));
            }
            Check(bits.Length-pos >= 9);
            return Pack(prefix+"1"+Encode(l+crop.Left/2)+Encode(r+crop.Right/2)
                +Encode(t+crop.Top/2)+Encode(b+crop.Bottom/2)+"11"+"11111111"
                +Convert.ToString(crop.SarX,2).PadLeft(16,'0')
                +Convert.ToString(crop.SarY,2).PadLeft(16,'0')+bits.Substring(pos));
        }
    }

    internal sealed class ReplayCrop
    {
        internal readonly int Width, Height, Left, Right, Top, Bottom, SarX, SarY;
        internal int VisibleWidth { get { return Width-Left-Right; } }
        internal int VisibleHeight { get { return Height-Top-Bottom; } }

        private static int Offset(int edge,int size,int signal)
        {
            return 2*(int)Math.Round((double)edge*size/(2*signal));
        }

        internal ReplayCrop(Display d,int width,int height)
        {
            if (d==null || d.Cloned || d.Rotation!=1 || d.SignalWidth<=0 || d.SignalHeight<=0 ||
                d.RegionWidth!=d.Width || d.RegionHeight!=d.Height || d.RegionX<0 || d.RegionY<0 ||
                d.Width<1 || d.Height<1 || (long)d.RegionX+d.Width>d.SignalWidth ||
                (long)d.RegionY+d.Height>d.SignalHeight || width<160 || height<120 ||
                width>8192 || height>8192 || ((width|height)&1)!=0)
                throw new InvalidDataException("Unsupported display or recording size.");
            Width=width; Height=height;
            Left=Offset(d.RegionX,width,d.SignalWidth);
            Right=Offset(d.SignalWidth-d.RegionX-d.Width,width,d.SignalWidth);
            Top=Offset(d.RegionY,height,d.SignalHeight);
            Bottom=Offset(d.SignalHeight-d.RegionY-d.Height,height,d.SignalHeight);
            if (Math.Max(Math.Max(Left,Right),Math.Max(Top,Bottom))<12 ||
                VisibleWidth<128 || VisibleHeight<96)
                throw new InvalidDataException("No usable RightPanel crop.");
            int x=VisibleHeight*16, y=VisibleWidth*9;
            int a=x,b=y;
            while(b!=0) { int m=a%b; a=b; b=m; }
            SarX=x/a; SarY=y/a;
            if(SarX>65535 || SarY>65535) throw new InvalidDataException("Unsupported aspect ratio.");
        }
    }
}
