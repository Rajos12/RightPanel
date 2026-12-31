using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace RightPanel
{
    internal sealed class Replays : IDisposable
    {
        private const string Settings=@"HKEY_CURRENT_USER\Software\RightPanel";
        private const string ShadowPlay=@"HKEY_CURRENT_USER\Software\NVIDIA Corporation\Global\ShadowPlay\NVSPCAPS";
        private readonly object gate=new object();
        private readonly HashSet<string> pending=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim queue=new SemaphoreSlim(1);
        private FileSystemWatcher watch;
        private volatile bool stopped;
        private DateTime since;
        internal event Action<string> Status;
        internal string Folder { get; private set; }

        internal static string DefaultFolder()
        {
            object path=Registry.GetValue(ShadowPlay,"DefaultPathW",null);
            string value=path is byte[] ? Encoding.Unicode.GetString((byte[])path).TrimEnd('\0') : path as string;
            return String.IsNullOrWhiteSpace(value)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"NVIDIA") : value;
        }

        internal static string SavedFolder()
        {
            string saved=Registry.GetValue(Settings,"ReplayFolder","") as string;
            return String.IsNullOrEmpty(saved) ? DefaultFolder() : saved;
        }
        internal static bool Auto { get { return Object.Equals(Registry.GetValue(Settings,"Replay16x9",0),1); } }
        internal static void Save(bool enabled,string folder)
        {
            Registry.SetValue(Settings,"ReplayFolder",folder);
            Registry.SetValue(Settings,"Replay16x9",enabled ? 1 : 0);
        }

        internal void Start(string folder)
        {
            Folder=Path.GetFullPath(folder);
            if(!Directory.Exists(Folder) || Folder.TrimEnd('\\')==Path.GetPathRoot(Folder).TrimEnd('\\'))
                throw new DirectoryNotFoundException(L.Text("Выберите папку записей NVIDIA.","Select your NVIDIA recording folder."));
            watch=new FileSystemWatcher(Folder,"*.DVR.mp4") {
                NotifyFilter=NotifyFilters.FileName, IncludeSubdirectories=true, InternalBufferSize=32768
            };
            watch.Created+=OnNew;
            watch.Renamed+=OnNew;
            watch.Error+=delegate(object sender,ErrorEventArgs e) {
                Report(L.Text("Наблюдение за записями прервано. Включите заново.","Recording watcher interrupted. Enable it again."));
            };
            since=DateTime.UtcNow;
            watch.EnableRaisingEvents=true;
        }

        private void Report(string message)
        {
            Action<string> handler=Status;
            if(handler!=null && !stopped) handler(message);
        }

        private async void OnNew(object sender,FileSystemEventArgs e)
        {
            var timer=Stopwatch.StartNew();
            var rename=e as RenamedEventArgs;
            if(rename!=null && Path.GetFileName(rename.OldFullPath).StartsWith(".rp-",StringComparison.OrdinalIgnoreCase)) return;
            string path=e.FullPath;
            if(!path.EndsWith(".DVR.mp4",StringComparison.OrdinalIgnoreCase)) return;
            lock(gate) if(stopped || !pending.Add(path)) return;
            try
            {
                await Task.Yield();
                await queue.WaitAsync().ConfigureAwait(false);
                try
                {
                    if(stopped || Engine.TrialStatus()!="") return;
                    string target=Engine.SavedTarget();
                    if(target==null) return;
                    Display display=Ccd.SelectedDisplay(target);
                    for(int i=0;!stopped;i++)
                    {
                        try
                        {
                            if(File.GetLastWriteTimeUtc(path)<since.AddSeconds(-1)) return;
                            if(!Fix(path,display,()=>stopped)) {
                                Report(L.Text("Откат пропущен. Полоса не найдена.","Replay skipped. No matching border."));
                                return;
                            }
                            string message=String.Format(L.Text("Откат 16:9 сохранён за {0} мс","Replay saved in 16:9 in {0} ms"),timer.ElapsedMilliseconds);
                            DiagnosticLog.Write(message);
                            Report(message);
                            return;
                        }
                        catch(FileNotFoundException) { return; }
                        catch(IOException) {
                            if(i>=80) throw;
                        }
                        await Task.Delay(i<10 ? 15 : 150).ConfigureAwait(false);
                    }
                }
                finally { queue.Release(); }
            }
            catch(Exception ex)
            {
                DiagnosticLog.Failure("Replay skipped",ex);
                Report(L.Text("Откат не изменён. Подробности в диагностике.","Replay unchanged. See diagnostics."));
            }
            finally { lock(gate) pending.Remove(path); }
        }

        // Hold the original against writes. Build a complete sibling file and
        // atomically replace the recording only after the new moov is flushed.
        internal static bool Fix(string path,Display display,Func<bool> cancelled)
        {
            if(!path.EndsWith(".DVR.mp4",StringComparison.OrdinalIgnoreCase) ||
                (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) return false;
            using(var src=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
            {
                var plan=ReplayMp4.Prepare(src,display);
                if(cancelled() || !ReplayCheck.Matches(path,plan.Crop)) return false;
                string temp=Path.Combine(Path.GetDirectoryName(path),".rp-"+Guid.NewGuid().ToString("N")+".tmp");
                DateTime modified=File.GetLastWriteTimeUtc(path);
                try
                {
                    using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    {
                        src.Position=0;
                        byte[] buffer=new byte[262144];
                        long left=plan.MovieOffset;
                        while(left>0)
                        {
                            if(cancelled()) return false;
                            int n=src.Read(buffer,0,(int)Math.Min(left,buffer.Length));
                            if(n==0) throw new EndOfStreamException();
                            output.Write(buffer,0,n);
                            left-=n;
                        }
                        output.Write(plan.Movie,0,plan.Movie.Length);
                        output.Flush(true);
                        if(output.Length!=plan.MovieOffset+plan.Movie.Length) throw new IOException("Incomplete MP4");
                    }
                    File.SetLastWriteTimeUtc(temp,modified);
                    if(cancelled() || File.GetLastWriteTimeUtc(path)!=modified || new FileInfo(path).Length!=src.Length)
                        return false;
                    File.Replace(temp,path,null);
                    return true;
                }
                finally { if(File.Exists(temp)) File.Delete(temp); }
            }
        }

        public void Dispose()
        {
            stopped=true;
            if(watch!=null) watch.Dispose();
        }
    }
}
