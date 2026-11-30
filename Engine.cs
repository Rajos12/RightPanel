using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RightPanel {
 internal static class Nv {
  [DllImport("nvapi64.dll", EntryPoint="nvapi_QueryInterface",CallingConvention=CallingConvention.Cdecl)] static extern IntPtr Query(uint id);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Init();
  [UnmanagedFunctionPointer(CallingConvention.Cdecl,CharSet=CharSet.Ansi)] delegate int Find(string name,out uint id);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Data(uint id,IntPtr input,IntPtr output);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Enum(uint id,uint index,IntPtr data);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Multi(ref uint id,uint count,IntPtr data);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Save(ref uint id,uint count,uint output,uint monitor);
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Revert(ref uint id,uint count);
  static T Fn<T>(uint id) { var p=Query(id); if(p==IntPtr.Zero) throw new Exception(L.Text("Интерфейс NVAPI недоступен: ", "NVAPI interface unavailable: ")+id.ToString("X")); return (T)(object)Marshal.GetDelegateForFunctionPointer(p,typeof(T)); }
  static void Check(int rc,string name) { if(rc!=0) throw new Exception(name+" NVAPI "+rc); }
  static void Put(IntPtr p,int off,int v) { Marshal.WriteInt32(p,off,v); }
  static void Float(IntPtr p,int off,float v) { Put(p,off,BitConverter.ToInt32(BitConverter.GetBytes(v),0)); }
  public static uint Id(string name) { Check(Fn<Init>(0x0150e828)(),"NvAPI Initialize"); uint id; Check(Fn<Find>(0xae457190)(name,out id),"NvAPI display"); return id; }
  public static bool Exists(uint id,int width,int height) {
   var d=Marshal.AllocHGlobal(144);
   try { for(uint i=0;i<256;i++){ for(int k=0;k<144;k+=4) Put(d,k,0); Put(d,0,65536+144); int rc=Fn<Enum>(0xa2072d59)(id,i,d); if(rc==-7)return false; Check(rc,"EnumCustomDisplay"); if(Marshal.ReadInt32(d,4)==width && Marshal.ReadInt32(d,8)==height)return true; } throw new Exception(L.Text("Слишком много пользовательских режимов.", "Too many custom modes")); }
   finally { Marshal.FreeHGlobal(d); }
  }
  public static void Create(uint id,int w,int h,string journal) {
   IntPtr input=Marshal.AllocHGlobal(32),d=Marshal.AllocHGlobal(144);
   try {
    for(int i=0;i<32;i+=4)Put(input,i,0); for(int i=0;i<144;i+=4)Put(d,i,0);
    Put(input,0,65536+32); Put(d,0,65536+144);Put(d,4,w);Put(d,8,h);Put(d,12,32);Put(d,16,21);
    Float(d,28,1);Float(d,32,1);Float(d,36,1);Float(d,40,1);
    Check(Fn<Data>(0x175167e9)(id,input,IntPtr.Add(d,44)),"GetTiming");
    byte[] b=new byte[144];Marshal.Copy(d,b,0,144);File.WriteAllBytes(journal,b);
    Check(Fn<Multi>(0x1f7db630)(ref id,1,d),"TryCustomDisplay");
    Check(Fn<Save>(0x49882876)(ref id,1,1,1),"SaveCustomDisplay");
   } finally { Marshal.FreeHGlobal(input);Marshal.FreeHGlobal(d); }
  }
  public static void Cleanup(uint id,string journal) {
   Fn<Revert>(0xcbbd40f0)(ref id,1);
   if(!File.Exists(journal)) return;
   byte[] b=File.ReadAllBytes(journal);if(b.Length!=144)throw new Exception(L.Text("Некорректный журнал режимов NVIDIA.", "Invalid NV mode journal"));
   int w=BitConverter.ToInt32(b,4),h=BitConverter.ToInt32(b,8);
   if(Exists(id,w,h)) {
    IntPtr p=Marshal.AllocHGlobal(144);try {Marshal.Copy(b,0,p,144);Check(Fn<Multi>(0x552e5b9b)(ref id,1,p),"DeleteCustomDisplay");}finally{Marshal.FreeHGlobal(p);}
   }
   File.Delete(journal);
  }
 }
 internal static class Engine {
  static readonly string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RightPanel");
  static string F(string n){return Path.Combine(Dir,n);}
  internal static Display ActiveDisplay(){var d=Ccd.Read();if(d.Length!=1)throw new Exception(L.Text("Нужен один активный монитор.", "Exactly one active display is required."));return d[0];}
  public static string Diagnose()
  {
   string report;
   try {
    var d=ActiveDisplay();
    report=d+string.Format(L.Text("\nДоступные частоты: {0} Гц\nЭксклюзивный полноэкранный режим может сместить изображение.",
        "\nAvailable refresh rates: {0} Hz\nExclusive fullscreen can move the image."),
        string.Join(", ",Ccd.Rates(d.Device,d.SignalWidth,d.SignalHeight)));
   } catch(Exception ex) {
    report=L.Text("Ошибка чтения дисплея: ","Could not read display: ")+ex.Message;
   }
   string journal=DiagnosticLog.Read();
   if(journal.Length==0) journal=L.Text("Записей пока нет. Запустите проверку режима.","No events yet. Run a display mode test.");
   return report+"\n\n"+L.Text("ЖУРНАЛ РАБОТЫ (UTC)","EVENT LOG (UTC)")+"\n"+journal;
  }
  // Keep the worker's on-disk status compatible with earlier builds and independent of UI language.
  private const string Preparing = "Подготовка пробного режима";
  private const string Checking = "Идёт проверка";
  private const string ConfirmPrefix = "Подтвердите за ";
  private const string ConfirmSuffix = " с";
  public static string TrialStatus(){try {if(!File.Exists(F("active")))return "";return File.ReadAllText(F("active"));}catch{return Checking;}}
  internal static bool HasSavedConfiguration() { return File.Exists(F("snapshot")); }
  internal static string TrialError()
  {
   try { return File.Exists(F("error")) ? File.ReadAllText(F("error")) : ""; }
   catch (IOException) { return ""; }
  }
  public static bool IsConfirmable(string status){return status.StartsWith(ConfirmPrefix,StringComparison.Ordinal);}
  public static bool CanConfirm(){return IsConfirmable(TrialStatus());}
  public static string LocalizeTrialStatus(string status)
  {
   if (!L.English) return status;
   if (status==Preparing) return "Preparing trial mode";
   if (IsConfirmable(status) && status.EndsWith(ConfirmSuffix,StringComparison.Ordinal))
    return "Confirm within "+status.Substring(ConfirmPrefix.Length,status.Length-ConfirmPrefix.Length-ConfirmSuffix.Length)+" s";
   return "Testing mode";
  }
  static void Spawn(string args){Process.Start(new ProcessStartInfo(Application.ExecutablePath,args){UseShellExecute=false,CreateNoWindow=true});}
  public static void StartTrial(int x,int y,int w,int h,int hz,int panelWidth,int panelHeight){
   DiagnosticLog.Write(string.Format("Trial requested: region=({0},{1}) {2}x{3}, signal={4}x{5} @ {6} Hz",
       x,y,w,h,panelWidth,panelHeight,hz));
   try { PrepareTrial(x,y,w,h,hz,panelWidth,panelHeight); }
   catch(Exception ex) { DiagnosticLog.Failure("Trial preparation failed",ex); throw; }
  }
  private static void PrepareTrial(int x,int y,int w,int h,int hz,int panelWidth,int panelHeight)
  {
   Directory.CreateDirectory(Dir);if(File.Exists(F("active"))||File.Exists(F("snapshot")))throw new Exception(L.Text("Уже есть пробная или сохранённая конфигурация. Сначала восстановите исходный режим.", "A trial or saved configuration already exists. Restore the original mode first."));
   var d=ActiveDisplay();
   DiagnosticLog.Write("Before trial: "+d);
   if(d.SignalWidth!=panelWidth || d.SignalHeight!=panelHeight || x<0 || y<0 || w<=0 || h<=0 ||
      (long)x+w>panelWidth || (long)y+h>panelHeight)
    throw new InvalidOperationException(L.Text("Область не подходит для текущего сигнала дисплея.",
        "The working area does not fit the current display signal."));
   if(!Ccd.Rates(d.Device,d.SignalWidth,d.SignalHeight).Contains(hz))throw new Exception(L.Text("Частота отсутствует в списке драйвера: ", "The driver does not list this refresh rate: ")+hz);
   uint id=Nv.Id(d.Device);if(Nv.Exists(id,w,h))throw new Exception(L.Text("Пользовательский режим уже существует. Для защиты существующих настроек выберите другое разрешение.", "A custom mode with these dimensions already exists. Choose a different resolution."));
   File.Delete(F("confirm"));
   File.Delete(F("cancel"));
   File.Delete(F("error"));
   File.WriteAllBytes(F("snapshot"),Ccd.Capture());File.WriteAllText(F("active"),Preparing);
   DiagnosticLog.Write("Original configuration captured. Starting trial worker.");
   try { Spawn("--worker "+x+" "+y+" "+w+" "+h+" "+hz+" "+panelWidth+" "+panelHeight); }
   catch { File.Delete(F("active")); File.Delete(F("snapshot")); throw; }
  }
  public static void Confirm()
  {
   try {
    if(!CanConfirm())throw new Exception(L.Text("Проверка ещё не готова.", "The trial is not ready to confirm."));
    DiagnosticLog.Write("Confirmation requested.");
    File.WriteAllText(F("confirm"),"yes");
   } catch(Exception ex) { DiagnosticLog.Failure("Confirmation failed",ex); throw; }
  }
  public static void Restore()
  {
   try {
    Directory.CreateDirectory(Dir);
    if(File.Exists(F("active"))) {
     DiagnosticLog.Write("Trial cancellation requested.");
     File.WriteAllText(F("cancel"),"yes");
     return;
    }
    if(!File.Exists(F("snapshot")))throw new Exception(L.Text("Исходная конфигурация не сохранена.", "There is no saved original configuration."));
    DiagnosticLog.Write("Manual restoration requested.");
    Spawn("--restore");
   } catch(Exception ex) { DiagnosticLog.Failure("Restoration request failed",ex); throw; }
  }
  static void RestoreNow()
  {
   DiagnosticLog.Write("Restoring original configuration.");
   var d=ActiveDisplay();
   uint id=Nv.Id(d.Device);
   Ccd.Restore(File.ReadAllBytes(F("snapshot")),true);
   Nv.Cleanup(id,F("nv-mode"));
   Ccd.Restore(File.ReadAllBytes(F("snapshot")),true);
   DiagnosticLog.Write("Original configuration restored.");
   File.Delete(F("snapshot"));
   File.Delete(F("confirm"));
   File.Delete(F("cancel"));
   File.Delete(F("active"));
  }
  public static void Worker(string[] args) {
   try {
    int x=int.Parse(args[1]),y=int.Parse(args[2]),w=int.Parse(args[3]),h=int.Parse(args[4]),hz=int.Parse(args[5]);var d=ActiveDisplay();
    int panelWidth=args.Length>7 ? int.Parse(args[6]) : 2560;
    int panelHeight=args.Length>7 ? int.Parse(args[7]) : 1080;
    DiagnosticLog.Write("Selecting physical timing.");
    Ccd.SelectTiming(d.Device,panelWidth,panelHeight,hz);
    uint id=Nv.Id(d.Device);
    DiagnosticLog.Write("Creating NVIDIA custom mode.");
    Nv.Create(id,w,h,F("nv-mode"));
    DiagnosticLog.Write("Validating working area with Windows CCD.");
    Ccd.ValidateRegion(d.Device,x,y,w,h,panelWidth,panelHeight,hz);
    DiagnosticLog.Write("Applying working area with Windows CCD.");
    Ccd.ApplyRegion(d.Device,x,y,w,h,panelWidth,panelHeight,hz);
    DiagnosticLog.Write("Trial mode applied. Waiting up to 15 seconds for confirmation.");
    var end=DateTime.UtcNow.AddSeconds(15);
    while(DateTime.UtcNow<end && !File.Exists(F("cancel"))){
     if(File.Exists(F("confirm"))) {
      Ccd.PersistCurrent();
      DiagnosticLog.Write("Trial confirmed and mode saved.");
      File.Delete(F("confirm"));
      File.Delete(F("active"));
      return;
     }
     File.WriteAllText(F("active"),ConfirmPrefix+Math.Max(0,(int)Math.Ceiling((end-DateTime.UtcNow).TotalSeconds))+ConfirmSuffix);Thread.Sleep(200);
    }
    DiagnosticLog.Write(File.Exists(F("cancel")) ? "Trial cancelled." : "Trial timed out.");
    RestoreNow();
   } catch(Exception ex){
    DiagnosticLog.Failure("Trial worker failed",ex);
    try { File.WriteAllText(F("error"),ex.ToString()); }
    finally {
     try { RestoreNow(); }
     catch(Exception rollback) {
      DiagnosticLog.Failure("Rollback failed",rollback);
      File.WriteAllText(F("error"),L.Text("Восстановление не завершилось. Повторите восстановление из главного окна.",
          "Restore failed. Retry restoration from the main window.")+"\r\n"+ex+"\r\n"+rollback);
      File.Delete(F("confirm"));
      File.Delete(F("cancel"));
      File.Delete(F("active"));
     }
    }
   }
  }
  public static void RestoreWorker(){try{RestoreNow();}catch(Exception ex){DiagnosticLog.Failure("Restore worker failed",ex);File.WriteAllText(F("error"),ex.ToString());}}
 }
 internal static class Program
 {
  [STAThread]
  private static void Main(string[] args)
  {
   if (args.Length > 0 && args[0] == "--worker") { Engine.Worker(args); return; }
   if (args.Length > 0 && args[0] == "--restore") { Engine.RestoreWorker(); return; }

   bool tray = args.Length > 0 && args[0] == "--tray";
   DiagnosticLog.Write(tray ? "Starting RightPanel in tray mode." : "Starting RightPanel.");
   try
   {
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    using (var window = new MainWindow(tray))
     Application.Run(window);
   }
   catch (Exception ex)
   {
    DiagnosticLog.Write("RightPanel stopped: " + ex);
    MessageBox.Show(
        L.Text("Не удалось открыть RightPanel.\nЖурнал: %LOCALAPPDATA%\\RightPanel\\diagnostic.log",
            "RightPanel could not open.\nLog: %LOCALAPPDATA%\\RightPanel\\diagnostic.log")
        + Environment.NewLine + Environment.NewLine + ex.GetBaseException().Message,
        "RightPanel",MessageBoxButtons.OK,MessageBoxIcon.Error);
   }
  }
 }
}
