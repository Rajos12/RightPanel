using System;
using System.IO;
using System.Text;
using System.Collections.Generic;

namespace RightPanel
{
    // NVIDIA MP4s have a final moov after mdat. No sample offsets change.
    internal sealed class ReplayMp4
    {
        internal ReplayCrop Crop;
        internal long MovieOffset;
        internal byte[] Movie;
        private byte[] data;
        private const int MaxHeader=16*1024*1024;
        private static void Check(bool ok)
        {
            if(!ok) throw new InvalidDataException("Expected an unmodified NVIDIA H.264 Instant Replay.");
        }
        private static int Int32At(byte[] p,int i)
        {
            return (p[i]<<24)|(p[i+1]<<16)|(p[i+2]<<8)|p[i+3];
        }
        private int Short(int i) { return data[i]*256+data[i+1]; }
        private void Put16(int i,int n) { data[i]=(byte)(n>>8); data[i+1]=(byte)n; }
        private void Put32(int i,int n) { Put16(i,n>>16); Put16(i+2,n); }

        private struct Box
        {
            internal int Start,End;
            internal int Body { get { return Start+8; } }
            internal string Kind;
        }

        private IEnumerable<Box> Children(Box parent,int skip)
        {
            int at=parent.Body+skip;
            Check(at<=parent.End);
            while(at<parent.End)
            {
                Check(parent.End-at>=8);
                int length=Int32At(data,at);
                Check(length>=8 && length<=parent.End-at);
                yield return new Box {Start=at,End=at+length,Kind=Encoding.ASCII.GetString(data,at+4,4)};
                at+=length;
            }
        }

        private Box One(Box parent,string type,int skip=0)
        {
            Box found=new Box();
            foreach(Box box in Children(parent,skip))
                if(box.Kind==type) { Check(found.End==0); found=box; }
            Check(found.End!=0);
            return found;
        }

        private void Load(Stream file)
        {
            var reader=new BinaryReader(file,Encoding.ASCII,true);
            file.Position=0;
            bool media=false;
            for(int i=0;i<32 && file.Position<file.Length;i++)
            {
                long start=file.Position;
                byte[] header=reader.ReadBytes(8);
                if(header.Length!=8) throw new EndOfStreamException();
                string kind=Encoding.ASCII.GetString(header,4,4);
                long size=(uint)Int32At(header,0);
                if(size==1) size=System.Net.IPAddress.NetworkToHostOrder(reader.ReadInt64());
                if(size==0 || size>file.Length-start) throw new EndOfStreamException();
                Check(size>=file.Position-start);
                if(kind=="moov")
                {
                    Check(media && start+size==file.Length && size<=MaxHeader && Int32At(header,0)==size);
                    MovieOffset=start;
                    file.Position=start;
                    data=reader.ReadBytes((int)size);
                    if(data.Length!=size) throw new EndOfStreamException();
                    return;
                }
                Check(kind=="ftyp" || kind=="mdat" || kind=="free" || kind=="wide" || kind=="skip");
                if(kind=="mdat") media=true;
                file.Position=start+size;
            }
            throw new EndOfStreamException();
        }

        private void VerifyNvidia(Box movie)
        {
            Box xtra=One(One(movie,"udta"),"Xtra");
            Check(xtra.End-xtra.Body<=262144);
            string tags=Encoding.ASCII.GetString(data,xtra.Body,xtra.End-xtra.Body).Replace("\0","");
            Check(tags.Contains("WM/EncodedBy") && tags.Contains("NVIDIA APP"));
            int start=tags.IndexOf("\"B64\"",StringComparison.Ordinal);
            Check(start>=0);
            start=tags.IndexOf('"',start+5)+1;
            int end=tags.IndexOf('"',start);
            Check(start>0 && end>start);
            string info=Encoding.UTF8.GetString(Convert.FromBase64String(tags.Substring(start,end-start)));
            Check(info.Contains("InstantReplay"));
        }

        internal static ReplayMp4 Prepare(Stream file, Display display)
        {
            var plan=new ReplayMp4();
            plan.Load(file);
            plan.Rewrite(display);
            return plan;
        }

        private void Rewrite(Display display)
        {
            var movie=new Box {Start=0,End=data.Length};
            VerifyNvidia(movie);
            Box track=new Box(),media=new Box();
            foreach(var item in Children(movie,0))
            {
                Check(item.Kind!="mvex");
                if(item.Kind!="trak") continue;
                var m=One(item,"mdia");
                var handler=One(m,"hdlr");
                Check(handler.End-handler.Body>=12);
                if(Encoding.ASCII.GetString(data,handler.Body+8,4)!="vide") continue;
                Check(track.End==0);
                track=item; media=m;
            }
            Check(track.End!=0);
            var head=One(track,"tkhd");
            var minf=One(media,"minf");
            var table=One(minf,"stbl");
            var desc=One(table,"stsd");
            Check(desc.End-desc.Body>=8 && Int32At(data,desc.Body+4)==1);
            var avc=One(desc,"avc1",8);
            var config=One(avc,"avcC",78);
            var aspect=One(avc,"pasp",78);
            Check(aspect.End-aspect.Body==8 && Int32At(data,aspect.Body)==Int32At(data,aspect.Body+4));
            int width=Short(avc.Body+24),height=Short(avc.Body+26);
            Check(head.End-head.Body>=84 && Int32At(data,head.End-8)==width<<16 &&
                  Int32At(data,head.End-4)==height<<16);
            Crop=new ReplayCrop(display,width,height);
            int p=config.Body;
            Check(config.End-p>=10 && data[p]==1 && (data[p+5]&31)==1);
            int oldSize=Short(p+6);
            Check(oldSize>=5 && oldSize<=4096 && p+8+oldSize<config.End);
            byte[] old=new byte[oldSize];
            Buffer.BlockCopy(data,p+8,old,0,oldSize);
            byte[] nal=ReplayAvc.Patch(old,Crop);
            int delta=nal.Length-oldSize;
            Put16(p+6,nal.Length);
            Put16(avc.Body+24,Crop.VisibleWidth);
            Put16(avc.Body+26,Crop.VisibleHeight);
            Put32(aspect.Body,Crop.SarX);
            Put32(aspect.Body+4,Crop.SarY);
            Put32(head.End-8,(int)Math.Round(Crop.VisibleHeight*16.0/9*65536));
            Put32(head.End-4,Crop.VisibleHeight<<16);
            foreach(var box in new[]{movie,track,media,minf,table,desc,avc,config})
                Put32(box.Start,box.End-box.Start+delta);
            Movie=new byte[data.Length+delta];
            Buffer.BlockCopy(data,0,Movie,0,p+8);
            Buffer.BlockCopy(nal,0,Movie,p+8,nal.Length);
            Buffer.BlockCopy(data,p+8+oldSize,Movie,p+8+nal.Length,data.Length-p-8-oldSize);
        }
    }
}
