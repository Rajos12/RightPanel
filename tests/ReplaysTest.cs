using System;
using System.IO;
using System.Linq;

namespace RightPanel
{
    internal static class ReplaysTest
    {
        static void Assert(bool ok) { if(!ok) throw new Exception("Replay assertion failed."); }

        static void Main(string[] args)
        {
            var display=new Display { RegionX=679,RegionY=0,Width=1881,Height=1080,
                SignalWidth=2560,SignalHeight=1080,RegionWidth=1881,RegionHeight=1080,Rotation=1 };
            var crop=new ReplayCrop(display,1254,720);
            Assert(crop.Left==332 && crop.VisibleWidth==922 && crop.VisibleHeight==720);
            Assert(crop.SarX==640 && crop.SarY==461);
            byte[] y=new byte[1254*720];
            Assert(!ReplayCheck.HasBars(y,1254,crop));
            for(int i=0;i<y.Length;i++) y[i]=(byte)(i%1254<332 ? 16 : 180);
            Assert(ReplayCheck.HasBars(y,1254,crop));
            for(int i=0;i<y.Length;i++) y[i]=180;
            Assert(!ReplayCheck.HasBars(y,1254,crop));
            byte[] sps={0x67,0x64,0,31,172,43,32,9,224,183,205,224,45,64,64,64,80,0,0,62,128,0,14,166,8,64,0};
            var fixedSps=ReplayAvc.Patch(sps,crop);
            Assert(fixedSps.Length==31);
            try { ReplayAvc.Patch(fixedSps,crop); throw new Exception("Double crop"); }
            catch(InvalidDataException) {}
            foreach(string input in args)
            {
                string copy=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".DVR.mp4");
                File.Copy(input,copy);
                try {
                    byte[] original=File.ReadAllBytes(copy);
                    long offset=ReplayMp4.Prepare(new MemoryStream(original),display).MovieOffset;
                    Assert(!Replays.Fix(copy,display,()=>true));
                    Assert(original.SequenceEqual(File.ReadAllBytes(copy)));
                    Assert(Replays.Fix(copy,display,()=>false));
                    byte[] result=File.ReadAllBytes(copy);
                    Assert(result.Take((int)offset).SequenceEqual(original.Take((int)offset)));
                    try { Replays.Fix(copy,display,()=>false); throw new Exception("Already corrected"); }
                    catch(InvalidDataException) {}
                    Assert(result.SequenceEqual(File.ReadAllBytes(copy)));
                    File.WriteAllBytes(copy,original.Take(40).ToArray());
                    try { Replays.Fix(copy,display,()=>false); throw new Exception("Truncated"); }
                    catch(EndOfStreamException) {}
                    Assert(new FileInfo(copy).Length==40);
                } finally { File.Delete(copy); }
            }
            Console.WriteLine("OK. Replay fixtures checked: "+args.Length);
        }
    }
}
