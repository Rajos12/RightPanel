using System;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using System.Threading;

namespace RightPanel
{
    internal static class DiagnosticLog
    {
        private const int MaxBytes = 128 * 1024;
        private static readonly string DirectoryPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RightPanel");
        private static readonly string LogPath = Path.Combine(DirectoryPath, "diagnostic.log");

        internal static void Write(string message)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    Directory.CreateDirectory(DirectoryPath);
                    using (var stream = new FileStream(LogPath,FileMode.OpenOrCreate,FileAccess.Write,FileShare.Read))
                    {
                        if (stream.Length >= MaxBytes) stream.SetLength(0);
                        stream.Seek(0,SeekOrigin.End);
                        using (var writer = new StreamWriter(stream,new UTF8Encoding(false)))
                            writer.WriteLine(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.fff 'UTC'",CultureInfo.InvariantCulture)
                                + "  " + message.Replace("\r"," ").Replace("\n"," "));
                    }
                    return;
                }
                catch (IOException) { if (attempt < 2) Thread.Sleep(8); }
                catch (UnauthorizedAccessException) { return; }
                catch (SecurityException) { return; }
            }
        }

        internal static void Failure(string operation, Exception error)
        {
            Write(operation + ": " + error.GetType().Name + " · " + error.Message);
        }

        internal static string Read()
        {
            try
            {
                using (var stream = new FileStream(LogPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
                using (var reader = new StreamReader(stream,Encoding.UTF8))
                    return reader.ReadToEnd();
            }
            catch (FileNotFoundException) { return ""; }
            catch (DirectoryNotFoundException) { return ""; }
            catch (IOException) { return L.Text("Журнал сейчас недоступен.","The log is currently unavailable."); }
            catch (UnauthorizedAccessException) { return L.Text("Нет доступа к журналу.","Access to the log was denied."); }
            catch (SecurityException) { return L.Text("Нет доступа к журналу.","Access to the log was denied."); }
        }
    }
}
