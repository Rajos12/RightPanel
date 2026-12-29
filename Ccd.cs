using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RightPanel
{
    internal sealed class Display
    {
        public string Device, Name, TargetPath;
        public int Width, Height, SignalWidth, SignalHeight, SourceWidth, SourceHeight;
        public int RegionX, RegionY, RegionWidth, RegionHeight, ClipX, ClipY, ClipWidth, ClipHeight;
        public int DesktopX, DesktopY;
        public double Hz, PathHz;
        public uint Rotation, Scaling, Technology, ScanLine;
        public bool Virtual, Cloned;
        public string Caption
        {
            get { return Device.Replace(@"\\.\DISPLAY","") + "  ·  " + Name; }
        }
        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0} {1}: desktop={2}×{3}, signal={4}×{5} @ {6:F3} Hz, surface={7}×{8}, region=({9},{10}) {11}×{12}, clip=({13},{14}) {15}×{16}, scaling={17}, rotation={18}, link={19}, pathHz={20:F3}, virtual={21}, clone={22}",
                Device, Name, Width, Height, SignalWidth, SignalHeight, Hz, SourceWidth, SourceHeight,
                RegionX, RegionY, RegionWidth, RegionHeight, ClipX, ClipY, ClipWidth, ClipHeight,
                Scaling, Rotation, Technology, PathHz, Virtual, Cloned);
        }
    }

    internal static partial class Ccd
    {
        private const uint QueryFlags = 0x2 | 0x10 | 0x40; // active, virtual mode, virtual refresh
        private const uint SetFlags = 0x20 | 0x8000 | 0x20000; // supplied, virtual mode/refresh aware
        private const uint Validate = 0x40, Apply = 0x80, Save = 0x200;
        private const int LegacyMagic = 0x31444352, SnapshotMagic = 0x32444352;
        private const int MaxPaths = 512, MaxModes = 4096;
        [StructLayout(LayoutKind.Sequential)] private struct Adapter { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] private struct Rational
        {
            public uint Num, Den;
            public double Value { get { return Den == 0 ? 0 : (double)Num / Den; } }
        }
        [StructLayout(LayoutKind.Sequential)] private struct Point
        {
            public int X, Y;
            public Point(int x,int y) { X=x; Y=y; }
        }
        [StructLayout(LayoutKind.Sequential)] private struct Rect
        {
            public int Left, Top, Right, Bottom;
            public Rect(int x,int y,int width,int height)
            { Left=x; Top=y; Right=checked(x+width); Bottom=checked(y+height); }
        }
        [StructLayout(LayoutKind.Sequential)] private struct SourcePath
        { public Adapter Adapter; public uint Id, Index, Status; }
        [StructLayout(LayoutKind.Sequential)] private struct Target
        {
            public Adapter Adapter; public uint Id, Index, OutputTechnology, Rotation, Scaling;
            public Rational Refresh;
            public uint Scanline, Available, Status;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Link
        {
            public SourcePath Source; public Target Target; public uint Flags;
            public bool Virtual { get { return (Flags & 8) != 0; } }
            public int SourceIndex { get { return Virtual ? (int)(Source.Index >> 16) : unchecked((int)Source.Index); } }
            public int TargetIndex { get { return Virtual ? (int)(Target.Index >> 16) : unchecked((int)Target.Index); } }
            public int ImageIndex { get { return Virtual ? (int)(Target.Index & 0xFFFF) : -1; } }
        }
        [StructLayout(LayoutKind.Sequential)] private struct Source
        { public uint Width, Height, Format; public Point Origin; }
        [StructLayout(LayoutKind.Sequential)] private struct Signal
        {
            public ulong PixelClock;
            public Rational HSync, VSync;
            public uint Width, Height, TotalWidth, TotalHeight, Additional, Scanline;
        }
        [StructLayout(LayoutKind.Sequential)] private struct DesktopImage
        { public Point Surface; public Rect Region, Clip; }
        [StructLayout(LayoutKind.Explicit, Size=64)] private struct Mode
        {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(4)] public uint Id;
            [FieldOffset(8)] public Adapter Adapter;
            [FieldOffset(16)] public Source Source;
            [FieldOffset(16)] public Signal Signal;
            [FieldOffset(16)] public DesktopImage Image;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Header
        {
            public uint Type, Size; public Adapter Adapter; public uint Id;
            public Header(uint type, Type packet, Adapter adapter, uint id)
            { Type=type; Size=(uint)Marshal.SizeOf(packet); Adapter=adapter; Id=id; }
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] private struct SourceName
        {
            public Header Header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] private struct TargetName
        {
            public Header Header; public uint Flags, Technology; public ushort Manufacturer, Product;
            public uint ConnectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=64)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Path;
        }
        [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] Link[] paths, ref uint numModes, [Out] Mode[] modes, IntPtr topology);
        [DllImport("user32.dll")] private static extern int SetDisplayConfig(uint pathCount, [In] Link[] paths, uint modeCount, [In] Mode[] modes, uint flags);
        [DllImport("user32.dll", EntryPoint="DisplayConfigGetDeviceInfo")] private static extern int GetName(ref SourceName source);
        [DllImport("user32.dll", EntryPoint="DisplayConfigGetDeviceInfo")] private static extern int GetName(ref TargetName target);

        static Ccd()
        {
            if (Marshal.SizeOf(typeof(Link)) != 72 || Marshal.SizeOf(typeof(Mode)) != 64 ||
                Marshal.SizeOf(typeof(TargetName)) != 420 || Marshal.SizeOf(typeof(SourceName)) != 84)
                throw new TypeLoadException(L.Text("Неверный размер структуры Win32 CCD.", "Unexpected Win32 CCD structure size."));
        }

        private sealed class State
        {
            public Link[] Links;
            public Mode[] Modes;
            public string[] Targets;
            public int Selected;
            public int Execute(uint action)
            {
                return SetDisplayConfig((uint)Links.Length, Links, (uint)Modes.Length, Modes, SetFlags | action);
            }
            public void Set(uint action)
            {
                Check(Execute(Validate), "SetDisplayConfig VALIDATE");
                Check(Execute(action), "SetDisplayConfig APPLY");
            }
        }

        private static void Check(int rc, string api)
        {
            if (rc != 0) throw new Win32Exception(rc, string.Format("{0}: {1} ({2})", api, new Win32Exception(rc).Message, rc));
        }
        private static State Query()
        {
            for (int attempt=0; attempt<5; ++attempt)
            {
                uint np, nm;
                Check(GetDisplayConfigBufferSizes(QueryFlags, out np, out nm), "GetDisplayConfigBufferSizes");
                if (np > MaxPaths || nm > MaxModes) throw new InvalidDataException(L.Text("Слишком много путей CCD.", "Too many CCD paths."));
                Link[] links = new Link[np]; Mode[] modes = new Mode[nm];
                int rc = QueryDisplayConfig(QueryFlags, ref np, links, ref nm, modes, IntPtr.Zero);
                if (rc == 122) continue;
                Check(rc, "QueryDisplayConfig");
                Array.Resize(ref links, (int)np); Array.Resize(ref modes, (int)nm);
                return new State { Links=links, Modes=modes };
            }
            throw new InvalidOperationException(L.Text("Список дисплеев изменяется. Повторите после завершения подключения.", "The display list is changing. Try again when the connection is ready."));
        }
        private static bool ValidMode(State s, int index, uint type)
        { return index >= 0 && index < s.Modes.Length && s.Modes[index].Type == type; }
        private static TargetName TargetInfo(Link path)
        {
            TargetName target = new TargetName();
            target.Header = new Header(2, typeof(TargetName), path.Target.Adapter, path.Target.Id);
            Check(GetName(ref target), "DisplayConfigGetDeviceInfo TARGET_NAME");
            return target;
        }
        private static Display Describe(State s, int at)
        {
            Link p = s.Links[at];
            SourceName name = new SourceName();
            name.Header = new Header(1, typeof(SourceName), p.Source.Adapter, p.Source.Id);
            Check(GetName(ref name),"DisplayConfigGetDeviceInfo SOURCE_NAME");
            TargetName target = TargetInfo(p);
            Display d = new Display { Device=name.Name, Name=target.Name, TargetPath=target.Path,
                Rotation=p.Target.Rotation, Scaling=p.Target.Scaling, Technology=p.Target.OutputTechnology,
                Virtual=p.Virtual, PathHz=p.Target.Refresh.Value };
            d.Cloned = s.Links.Count(t => t.Source.Adapter.Equals(p.Source.Adapter) && t.Source.Id == p.Source.Id) > 1;
            if (ValidMode(s, p.SourceIndex, 1))
            {
                Source m = s.Modes[p.SourceIndex].Source;
                d.Width=(int)m.Width; d.Height=(int)m.Height; d.DesktopX=m.Origin.X; d.DesktopY=m.Origin.Y;
            }
            if (ValidMode(s, p.TargetIndex, 2))
            {
                Signal m = s.Modes[p.TargetIndex].Signal;
                d.SignalWidth=(int)m.Width; d.SignalHeight=(int)m.Height; d.Hz=m.VSync.Value; d.ScanLine=m.Scanline;
            }
            if (ValidMode(s, p.ImageIndex, 3))
            {
                DesktopImage m = s.Modes[p.ImageIndex].Image;
                d.SourceWidth=m.Surface.X; d.SourceHeight=m.Surface.Y;
                d.RegionX=m.Region.Left; d.RegionY=m.Region.Top;
                d.RegionWidth=m.Region.Right-m.Region.Left; d.RegionHeight=m.Region.Bottom-m.Region.Top;
                d.ClipX=m.Clip.Left; d.ClipY=m.Clip.Top;
                d.ClipWidth=m.Clip.Right-m.Clip.Left; d.ClipHeight=m.Clip.Bottom-m.Clip.Top;
            }
            return d;
        }
        private static Display[] Displays(State s)
        {
            Display[] result = new Display[s.Links.Length];
            for(int i=0;i<result.Length;++i) result[i]=Describe(s,i);
            return result;
        }
        public static Display[] Read() { return Displays(Query()); }
        internal static int UniqueDisplay(Display[] displays, string target)
        {
            int index=Array.FindIndex(displays,d=>string.Equals(d.TargetPath,target,StringComparison.OrdinalIgnoreCase));
            if(string.IsNullOrEmpty(target) || index < 0 || displays.Count(d=>StringComparer.OrdinalIgnoreCase.Equals(d.TargetPath,target))!=1)
                throw new InvalidOperationException(L.Text("Выбранный монитор недоступен. Проверьте подключение.", "Selected monitor unavailable. Check the connection."));
            if(displays[index].Cloned) throw new InvalidOperationException(L.Text("Этот источник Windows сейчас используется группой дублирования.", "This Windows display source is currently part of a clone group."));
            if(displays[index].Rotation != 1) throw new InvalidOperationException(L.Text("Для этого профиля нужна обычная ориентация экрана.", "This profile requires the default screen orientation."));
            return index;
        }
        public static Display SelectedDisplay(string target)
        {
            Display[] active=Read();
            return active[UniqueDisplay(active,target)];
        }
        private static bool TimingMatches(Display d, int width, int height, double hz)
        {
            return d.SignalWidth == width && d.SignalHeight == height && Math.Abs(d.Hz-hz)<0.25 &&
                d.ScanLine == 1 && (d.PathHz <= 0 || Math.Abs(d.PathHz-hz)<0.25);
        }
        public static void SelectTiming(string target,int physicalWidth,int physicalHeight,double hz)
        {
            Display active=SelectedDisplay(target);
            if(TimingMatches(active,physicalWidth,physicalHeight,hz)) return;
            RequestTiming(active.Device,physicalWidth,physicalHeight,hz);
            for (int i=0;i<8;++i)
            {
                active=SelectedDisplay(target);
                if(TimingMatches(active,physicalWidth,physicalHeight,hz)) return;
                Thread.Sleep(70);
            }
            throw new InvalidOperationException(L.Text("Драйвер выбрал другой физический режим: ", "The driver selected a different physical mode: ") + active);
        }
        public static bool Matches(Display d,int x,int y,int width,int height,int physicalWidth,int physicalHeight,double hz)
        {
            return d.Virtual && !d.Cloned && d.Rotation==1 && TimingMatches(d,physicalWidth,physicalHeight,hz) &&
                d.Width==width && d.Height==height && d.SourceWidth==physicalWidth && d.SourceHeight==physicalHeight &&
                d.RegionX==x && d.RegionY==y && d.RegionWidth==width && d.RegionHeight==height &&
                d.ClipX==0 && d.ClipY==0 && d.ClipWidth==width && d.ClipHeight==height &&
                (d.Scaling==1 || d.Scaling==2 || d.Scaling==3 || d.Scaling==4);
        }
        // Keep touching edges together. The primary origin must remain (0,0), including
        // when the selected display is to the left of or above the primary.
        private static void ResizeDesktop(State state,int index,int width,int height)
        {
            int source=state.Links[index].SourceIndex;
            Source old=state.Modes[source].Source;
            int right=checked(old.Origin.X+(int)old.Width), bottom=checked(old.Origin.Y+(int)old.Height);
            int dx=width-(int)old.Width, dy=height-(int)old.Height;
            foreach(int other in state.Links.Select(p=>p.SourceIndex).Distinct())
            {
                if(!ValidMode(state,other,1)) throw new InvalidDataException("CCD source");
                Point origin=state.Modes[other].Source.Origin;
                if(right<=0 ? origin.X<right : origin.X>=right) origin.X+=right<=0 ? -dx : dx;
                if(bottom<=0 ? origin.Y<bottom : origin.Y>=bottom) origin.Y+=bottom<=0 ? -dy : dy;
                state.Modes[other].Source.Origin=origin;
            }
            state.Modes[source].Source.Width=(uint)width;
            state.Modes[source].Source.Height=(uint)height;
        }

        private static State PlanRegion(byte[] snapshot,int x,int y,int width,int height,int physicalWidth,int physicalHeight,double hz)
        {
            if(x<0 || y<0 || width<=0 || height<=0 || (long)x+width>physicalWidth || (long)y+height>physicalHeight)
                throw new ArgumentOutOfRangeException("region",L.Text("Рабочая область выходит за края физического сигнала.", "The working area extends beyond the physical signal."));
            // NVAPI can temporarily rearrange the desktop. Start from the pre-trial
            // layout and take only the selected signal timing from the live driver.
            State state=Decode(snapshot), live=Query();
            Rebind(state,live);
            int i=state.Selected;
            Display[] displays=Displays(live);
            int current=UniqueDisplay(displays,state.Targets[i]);
            Link path=state.Links[i];
            if(!TimingMatches(displays[current],physicalWidth,physicalHeight,hz)) throw new InvalidOperationException(L.Text("Запрошенный физический режим сейчас не активен.", "The requested physical mode is not active."));
            CopySignal(live,current,state,i);
            if(!path.Virtual || !ValidMode(state,path.ImageIndex,3) || !ValidMode(state,path.SourceIndex,1))
                throw new NotSupportedException(L.Text("Драйвер не предоставил этому дисплею виртуальный режим CCD.", "The driver did not expose a virtual CCD mode for this display."));
            // DWM renders the source at the logical size and places it on an equally sized rectangle.
            // The complete VidPn surface has the signal's active dimensions, including the damaged strip.
            ResizeDesktop(state,i,width,height);
            state.Modes[path.ImageIndex].Image=new DesktopImage { Surface=new Point(physicalWidth,physicalHeight),
                Region=new Rect(x,y,width,height), Clip=new Rect(0,0,width,height) };
            state.Links[i].Target.Scaling=1; // DISPLAYCONFIG_SCALING_IDENTITY
            return state;
        }
        public static Action ApplyRegion(byte[] snapshot,int x,int y,int width,int height,int physicalWidth,int physicalHeight,double hz)
        {
            string target=SavedTarget(snapshot);
            SelectTiming(target,physicalWidth,physicalHeight,hz);
            State candidate=PlanRegion(snapshot,x,y,width,height,physicalWidth,physicalHeight,hz);
            Display[] expected=Displays(candidate);
            candidate.Set(Apply);
            Action<bool> verify=delegate(bool save) {
                State live=Query();
                Display[] read=Displays(live);
                Display actual=read[UniqueDisplay(read,target)], wanted=expected[candidate.Selected];
                if(!Matches(actual,x,y,width,height,physicalWidth,physicalHeight,hz) ||
                    actual.DesktopX!=wanted.DesktopX || actual.DesktopY!=wanted.DesktopY)
                    throw new InvalidOperationException(L.Text("Фактические параметры после SetDisplayConfig отличаются: ", "Actual settings after SetDisplayConfig differ: ")+actual);
                VerifyGeometry(expected,read,candidate.Selected);
                if(save) live.Set(Apply | Save);
            };
            verify(false);
            return delegate { verify(true); };
        }

        private static byte[] RawArray<T>(T[] data) where T:struct
        {
            byte[] raw=new byte[checked(Marshal.SizeOf(typeof(T))*data.Length)];
            if (raw.Length == 0) return raw;
            GCHandle pin=GCHandle.Alloc(data,GCHandleType.Pinned);
            try { Marshal.Copy(pin.AddrOfPinnedObject(),raw,0,raw.Length); }
            finally { pin.Free(); }
            return raw;
        }
        private static T[] ReadArray<T>(BinaryReader input,int limit) where T:struct
        {
            int count=input.ReadInt32();
            if(count<1 || count>limit) throw new InvalidDataException(L.Text("Неверное количество записей CCD.", "Invalid number of CCD records."));
            int size=checked(count*Marshal.SizeOf(typeof(T)));
            byte[] raw=input.ReadBytes(size);
            if(raw.Length!=size) throw new EndOfStreamException();
            T[] result=new T[count];
            GCHandle pin=GCHandle.Alloc(result,GCHandleType.Pinned);
            try { Marshal.Copy(raw,0,pin.AddrOfPinnedObject(),size); }
            finally { pin.Free(); }
            return result;
        }
        public static byte[] Capture(string target)
        {
            State s=Query();
            Display[] displays=Displays(s);
            int selected=UniqueDisplay(displays,target);
            if(!ValidMode(s,s.Links[selected].ImageIndex,3))
                throw new NotSupportedException(L.Text("Нет виртуального режима CCD.", "No virtual CCD mode available."));
            using(var output=new MemoryStream())
            using(var w=new BinaryWriter(output,Encoding.UTF8,true))
            {
                w.Write(SnapshotMagic);
                w.Write(selected);
                w.Write(s.Links.Length); w.Write(RawArray(s.Links));
                w.Write(s.Modes.Length); w.Write(RawArray(s.Modes));
                foreach(Display display in displays)
                {
                    string id=display.TargetPath;
                    if(string.IsNullOrEmpty(id)) throw new InvalidOperationException(L.Text("Монитор не сообщил постоянный путь устройства.", "The monitor did not report a persistent device path."));
                    w.Write(id);
                }
                w.Flush();
                using(var hash=System.Security.Cryptography.SHA256.Create())
                    w.Write(hash.ComputeHash(output.ToArray()));
                return output.ToArray();
            }
        }
        private static State Decode(byte[] snapshot)
        {
            if(snapshot==null || snapshot.Length<48 || snapshot.Length>1024*1024)
                throw new InvalidDataException(L.Text("Повреждён снимок конфигурации дисплеев.", "The display configuration snapshot is corrupt."));
            int end=snapshot.Length-32;
            using(var hash=System.Security.Cryptography.SHA256.Create())
                if(!hash.ComputeHash(snapshot,0,end).SequenceEqual(snapshot.Skip(end)))
                    throw new InvalidDataException(L.Text("Контрольная сумма снимка конфигурации неверна.", "The display configuration snapshot checksum is invalid."));
            using(var input=new BinaryReader(new MemoryStream(snapshot,0,end,false)))
            {
                int magic=input.ReadInt32();
                if(magic!=SnapshotMagic && magic!=LegacyMagic) throw new InvalidDataException(L.Text("Неизвестный формат снимка CCD.", "Unknown CCD snapshot format."));
                int selected=magic==LegacyMagic ? 0 : input.ReadInt32();
                State s=new State {Selected=selected, Links=ReadArray<Link>(input,MaxPaths), Modes=ReadArray<Mode>(input,MaxModes)};
                if(selected<0 || selected>=s.Links.Length || (magic==LegacyMagic && s.Links.Length!=1))
                    throw new InvalidDataException(L.Text("Не удалось определить сохранённый монитор.", "Cannot identify saved monitor."));
                s.Targets=new string[s.Links.Length];
                for(int i=0;i<s.Targets.Length;++i) s.Targets[i]=input.ReadString();
                if(input.BaseStream.Position!=end || s.Targets.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=s.Links.Length)
                    throw new InvalidDataException(L.Text("Некорректный список мониторов в снимке.", "Invalid monitor list in the snapshot."));
                return s;
            }
        }

        private static void Rebind(State saved, State live)
        {
            string[] devices=live.Links.Select(p=>TargetInfo(p).Path).ToArray();
            if(live.Links.Length!=saved.Links.Length || devices.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=devices.Length)
                throw new InvalidOperationException(L.Text("Набор подключённых дисплеев изменился. Возвратите исходное подключение.", "The set of connected displays has changed. Reconnect the original displays."));
            for(int i=0;i<saved.Links.Length;++i)
            {
                int liveIndex=Array.FindIndex(devices,id=>StringComparer.OrdinalIgnoreCase.Equals(id,saved.Targets[i]));
                if(liveIndex<0) throw new InvalidOperationException(L.Text("Исходный монитор сейчас не подключён.", "The original monitor is not connected."));
                Link current=live.Links[liveIndex], old=saved.Links[i];
                // LUIDs are valid only until reboot. Keep the saved path graph and modes, but
                // remap owners using the persistent PnP target and current source/target IDs.
                if(old.Virtual!=current.Virtual)
                    throw new InvalidOperationException(L.Text("Изменились возможности драйвера на пути дисплея.", "Driver capabilities for this display path have changed."));
                for(int j=0;j<i;++j)
                {
                    int other=Array.FindIndex(devices,id=>StringComparer.OrdinalIgnoreCase.Equals(id,saved.Targets[j]));
                    bool priorShared=saved.Links[j].SourceIndex==old.SourceIndex;
                    bool nowShared=live.Links[other].Source.Adapter.Equals(current.Source.Adapter) && live.Links[other].Source.Id==current.Source.Id;
                    if(priorShared!=nowShared) throw new InvalidOperationException(L.Text("Изменилась группа дублирования дисплеев.", "The display clone group has changed."));
                }
                int si=old.SourceIndex, ti=old.TargetIndex, di=old.ImageIndex;
                if(!ValidMode(saved,si,1) || !ValidMode(saved,ti,2))
                    throw new InvalidDataException(L.Text("Неверные индексы режимов в снимке.", "Invalid mode indices in the snapshot."));
                saved.Modes[si].Adapter=current.Source.Adapter; saved.Modes[si].Id=current.Source.Id;
                saved.Modes[ti].Adapter=current.Target.Adapter; saved.Modes[ti].Id=current.Target.Id;
                if(ValidMode(saved,di,3))
                {
                    saved.Modes[di].Adapter=current.Target.Adapter;
                    saved.Modes[di].Id=current.Target.Id;
                }
                old.Source.Adapter=current.Source.Adapter; old.Source.Id=current.Source.Id;
                old.Target.Adapter=current.Target.Adapter; old.Target.Id=current.Target.Id;
                saved.Links[i]=old;
            }
        }
        private static bool SameGeometry(Display a,Display b)
        {
            return a.Width==b.Width && a.Height==b.Height && a.DesktopX==b.DesktopX && a.DesktopY==b.DesktopY &&
                a.SourceWidth==b.SourceWidth && a.SourceHeight==b.SourceHeight && a.SignalWidth==b.SignalWidth &&
                a.SignalHeight==b.SignalHeight && Math.Abs(a.Hz-b.Hz)<0.02 && Math.Abs(a.PathHz-b.PathHz)<0.02 &&
                a.RegionX==b.RegionX && a.RegionY==b.RegionY && a.RegionWidth==b.RegionWidth &&
                a.RegionHeight==b.RegionHeight && a.ClipX==b.ClipX && a.ClipY==b.ClipY &&
                a.ClipWidth==b.ClipWidth && a.ClipHeight==b.ClipHeight && a.Rotation==b.Rotation &&
                a.Scaling==b.Scaling && a.ScanLine==b.ScanLine && a.Cloned==b.Cloned;
        }
        public static string SavedTarget(byte[] snapshot)
        {
            State saved=Decode(snapshot);
            return saved.Targets[saved.Selected];
        }

        private static void CopySignal(State from,int src,State to,int dest)
        {
            Link a=from.Links[src], b=to.Links[dest];
            if(!ValidMode(from,a.TargetIndex,2) || !ValidMode(to,b.TargetIndex,2))
                throw new InvalidDataException("CCD target");
            to.Modes[b.TargetIndex].Signal=from.Modes[a.TargetIndex].Signal;
            to.Links[dest].Target.Refresh=a.Target.Refresh;
            to.Links[dest].Target.Scanline=a.Target.Scanline;
            to.Links[dest].Target.Scaling=a.Target.Scaling;
        }

        private static State PlanRestore(byte[] snapshot,bool rollback)
        {
            State saved=Decode(snapshot), live=Query();
            string target=saved.Targets[saved.Selected];
            int current=UniqueDisplay(Displays(live),target);
            // An immediate rollback should also undo any temporary NVAPI changes.
            // For a later restore (including 0.3.0), preserve the current neighbours.
            if(rollback && saved.Targets.Length==live.Links.Length &&
                live.Links.All(p=>saved.Targets.Contains(TargetInfo(p).Path,StringComparer.OrdinalIgnoreCase)))
            {
                Rebind(saved,live);
                return saved;
            }
            Link old=saved.Links[saved.Selected], now=live.Links[current];
            if(!ValidMode(saved,old.SourceIndex,1) || !ValidMode(saved,old.ImageIndex,3) ||
                !ValidMode(live,now.SourceIndex,1) || !ValidMode(live,now.ImageIndex,3))
                throw new InvalidDataException(L.Text("Недоступен исходный виртуальный режим.", "Original virtual mode unavailable."));
            CopySignal(saved,saved.Selected,live,current);
            Source source=saved.Modes[old.SourceIndex].Source;
            ResizeDesktop(live,current,(int)source.Width,(int)source.Height);
            live.Modes[now.SourceIndex].Source.Format=source.Format;
            live.Modes[now.ImageIndex].Image=saved.Modes[old.ImageIndex].Image;
            live.Targets=live.Links.Select(p=>TargetInfo(p).Path).ToArray();
            live.Selected=current;
            return live;
        }

        public static void Restore(byte[] snapshot,bool rollback,Action cleanup)
        {
            State plan=PlanRestore(snapshot,rollback);
            Display[] expected=Displays(plan);
            plan.Set(Apply | Save);
            VerifyGeometry(expected,Read(),-1);
            if(cleanup==null) return;
            cleanup();
            Rebind(plan,Query());
            plan.Set(Apply | Save);
            VerifyGeometry(expected,Read(),-1);
        }

        private static void VerifyGeometry(Display[] expected,Display[] actual,int skip)
        {
            if(actual.Length!=expected.Length)
                throw new InvalidOperationException(L.Text("Состав мониторов изменился.", "Connected monitors changed."));
            foreach(Display wanted in expected)
            {
                if(skip>=0 && wanted==expected[skip]) continue;
                Display match=Array.Find(actual,d=>StringComparer.OrdinalIgnoreCase.Equals(d.TargetPath,wanted.TargetPath));
                if(match==null || !SameGeometry(wanted,match))
                    throw new InvalidOperationException(L.Text("Драйвер изменил параметры. Ожидалось: ", "Unexpected display settings. Expected: ")+wanted+L.Text("; получено: ", "; received: ")+match);
            }
        }
    }
}
