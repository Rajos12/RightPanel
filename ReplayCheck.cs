using System;
using System.IO;
using System.Runtime.InteropServices;

namespace RightPanel
{
    // Read luma only, from the first decoded frame. Games may bypass desktop
    // capture entirely, even when their resolution matches the shifted desktop.
    internal static class ReplayCheck
    {
        private const int Video=-4;
        [DllImport("mfplat.dll")] private static extern int MFStartup(int version,int flags);
        [DllImport("mfplat.dll")] private static extern int MFShutdown();
        [DllImport("mfplat.dll")] private static extern int MFCreateMediaType(out MediaType type);
        [DllImport("mfreadwrite.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        private static extern int MFCreateSourceReaderFromURL(string path,IntPtr options,out Reader reader);

        // Only the used vtable slots are callable. Reserved slots retain native order.
        [ComImport,Guid("70AE66F2-C809-4E4F-8915-BDCB406B7993"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface Reader
        {
            void Reserved0(); void Select(int index,int selected); void Reserved2();
            void GetTypeAt(int index,out MediaType type);
            void SetTypeAt(int index,IntPtr reserved,MediaType type);
            void Reserved5();
            void Read(int index,int flags,out int actual,out int status,out long time,out Sample sample);
        }
        [ComImport,Guid("44AE0FA8-EA31-4109-8D2E-4CAE4997C555"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface MediaType
        {
            void A0(); void A1(); void A2(); void A3();
            [PreserveSig] int GetUInt32(ref Guid key,out int value);
            void GetUInt64(ref Guid key,out long value);
            void A6(); void A7(); void A8(); void A9(); void A10(); void A11(); void A12();
            void A13(); void A14(); void A15(); void A16(); void A17(); void A18(); void A19();
            void A20(); void SetGuid(ref Guid key,ref Guid value);
        }
        [ComImport,Guid("C40A00F2-B93A-4D80-AE8C-5A1C634F58E4"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface Sample
        {
            void A0(); void A1(); void A2(); void A3(); void A4(); void A5(); void A6(); void A7(); void A8(); void A9();
            void A10(); void A11(); void A12(); void A13(); void A14(); void A15(); void A16(); void A17(); void A18(); void A19();
            void A20(); void A21(); void A22(); void A23(); void A24(); void A25(); void A26(); void A27(); void A28(); void A29();
            void A30(); void A31(); void A32(); void A33(); void A34(); void A35(); void A36(); void A37();
            void Contiguous(out MediaBuffer buffer);
        }
        [ComImport,Guid("045FA593-8799-42B8-BC8D-8968C6453507"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface MediaBuffer
        {
            void Lock(out IntPtr bytes,out int max,out int length);
            void Unlock();
        }
        private static void Release(object obj) { if(obj!=null) Marshal.ReleaseComObject(obj); }

        internal static bool Matches(string path, ReplayCrop crop)
        {
            Marshal.ThrowExceptionForHR(MFStartup(0x20070,0));
            Reader reader=null;
            MediaType request=null,actual=null;
            Sample sample=null;
            MediaBuffer buffer=null;
            try
            {
                Marshal.ThrowExceptionForHR(MFCreateSourceReaderFromURL(path,IntPtr.Zero,out reader));
                reader.Select(-2,0);
                reader.Select(Video,1);
                Marshal.ThrowExceptionForHR(MFCreateMediaType(out request));
                Guid major=new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
                Guid video=new Guid("73646976-0000-0010-8000-00aa00389b71");
                Guid subtype=new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
                Guid nv12=new Guid("3231564e-0000-0010-8000-00aa00389b71");
                request.SetGuid(ref major,ref video);
                request.SetGuid(ref subtype,ref nv12);
                reader.SetTypeAt(Video,IntPtr.Zero,request);
                for(int i=0;i<8 && sample==null;i++)
                {
                    int stream,flags; long time;
                    reader.Read(Video,0,out stream,out flags,out time,out sample);
                    if((flags&3)!=0) return false;
                }
                if(sample==null) return false;
                reader.GetTypeAt(Video,out actual);
                Guid sizeKey=new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
                Guid strideKey=new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
                long size; int stride;
                actual.GetUInt64(ref sizeKey,out size);
                if((size>>32)<crop.Width || (size>>32)>=crop.Width+16 || (uint)size<crop.Height || (uint)size>=crop.Height+16) return false;
                if(actual.GetUInt32(ref strideKey,out stride)<0) stride=(int)(size>>32);
                sample.Contiguous(out buffer);
                IntPtr bytes; int max,len;
                buffer.Lock(out bytes,out max,out len);
                try
                {
                    if(stride<crop.Width || (long)stride*crop.Height>len || len>max || stride>32768) return false;
                    byte[] y=new byte[stride*crop.Height];
                    Marshal.Copy(bytes,y,0,y.Length);
                    return HasBars(y,stride,crop);
                }
                finally { buffer.Unlock(); }
            }
            finally
            {
                Release(buffer); Release(sample); Release(actual); Release(request); Release(reader);
                MFShutdown();
            }
        }

        internal static bool HasBars(byte[] y,int stride,ReplayCrop c)
        {
            int x2=c.Width-c.Right,y2=c.Height-c.Bottom;
            return Edge(y,stride,0,0,c.Left-3,c.Height,c.Left,0,24,c.Height)
                && Edge(y,stride,x2+3,0,c.Right-3,c.Height,x2-24,0,24,c.Height)
                && Edge(y,stride,0,0,c.Width,c.Top-3,0,c.Top,c.Width,24)
                && Edge(y,stride,0,y2+3,c.Width,c.Bottom-3,0,y2-24,c.Width,24);
        }

        private static bool Edge(byte[] y,int stride,int x,int top,int w,int h,int ix,int iy,int iw,int ih)
        {
            if(w<=0 || h<=0) return true;
            // Small bright cursors and compression noise in a border are normal.
            return Light(y,stride,x,top,w,h)<0.008 && Light(y,stride,ix,iy,iw,ih)>0.001;
        }
        private static double Light(byte[] y,int stride,int x,int top,int w,int h)
        {
            int count=0,total=0;
            for(int j=top;j<top+h;j+=3)
                for(int i=x;i<x+w;i+=3) { if(y[j*stride+i]>25) count++; total++; }
            return (double)count/total;
        }
    }
}
