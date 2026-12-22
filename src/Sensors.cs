using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
namespace NoxHub;
internal record SensorSnapshot(string CpuName,double? CpuTemp,double? CpuLoad,string GpuName,double? GpuTemp,double? GpuLoad,double? Hotspot,double? Fan,double? RamUsed,double? RamTotal,string Status,string CpuSensor,string Report);
internal sealed class Sensors:IDisposable
{
    internal static bool IsElevated()
    {
        try{using var identity=System.Security.Principal.WindowsIdentity.GetCurrent();return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);}catch{return false;}
    }
    static string PawnIoRegistration()
    {
        try{using var k=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");return k!=null?"entrée de service détectée (état non vérifié)":"entrée PawnIO non trouvée";}
        catch{return "registre inaccessible";}
    }
    Computer? computer;
    readonly object gate=new();
    [StructLayout(LayoutKind.Sequential)] struct MemoryStatus { public uint Length,Load; public ulong TotalPhys,AvailPhys,TotalPageFile,AvailPageFile,TotalVirtual,AvailVirtual,AvailExtendedVirtual; }
    [DllImport("kernel32.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    static IEnumerable<ISensor> All(IHardware h){h.Update();foreach(var s in h.Sensors)yield return s;foreach(var sub in h.SubHardware)foreach(var s in All(sub))yield return s;}
    static double? Find(IEnumerable<ISensor> s,SensorType t,params string[] names)
    {
        foreach(string name in names){var x=s.FirstOrDefault(x=>x.SensorType==t&&x.Value.HasValue&&x.Name.Contains(name,StringComparison.OrdinalIgnoreCase));if(x?.Value is float v&&float.IsFinite(v))return v;}
        return null;
    }
    static ISensor? TemperatureSensor(IEnumerable<ISensor> source,params string[] names)
    {
        var valid=source.Where(x=>x.SensorType==SensorType.Temperature&&x.Value is float v&&float.IsFinite(v)&&v>0&&v<=140).ToArray();
        foreach(var name in names){var x=valid.FirstOrDefault(x=>x.Name.Contains(name,StringComparison.OrdinalIgnoreCase));if(x!=null)return x;}
        return null;
    }
    static double? Temperature(IEnumerable<ISensor> source,params string[] names)=>TemperatureSensor(source,names)?.Value;
    static string Report(IEnumerable<ISensor> cpu,IEnumerable<ISensor> motherboard,ISensor? selected,string source)
    {
        var rows=new List<string>{"NOX Hub 2.1.2 — Diagnostic capteur CPU","Source sélectionnée : "+source,"Élévation : "+(IsElevated()?"administrateur":"standard"),"PawnIO : "+PawnIoRegistration(),"Version bibliothèque : "+typeof(Computer).Assembly.GetName().Version,"Capteurs CPU :"};
        foreach(var x in cpu.Where(x=>x.SensorType==SensorType.Temperature))rows.Add(x.Name+" = "+(x.Value.HasValue?x.Value.Value.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" °C":"indisponible"));
        rows.Add("Capteurs carte mère :");foreach(var x in motherboard.Where(x=>x.SensorType==SensorType.Temperature))rows.Add(x.Name+" = "+(x.Value.HasValue?x.Value.Value.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture)+" °C":"indisponible"));
        return string.Join(Environment.NewLine,rows);
    }
    public SensorSnapshot Read()
    {
        lock(gate)
        {
            var mem=new MemoryStatus{Length=(uint)Marshal.SizeOf<MemoryStatus>()};bool hasMem=GlobalMemoryStatusEx(ref mem);double? total=hasMem?mem.TotalPhys/1073741824d:null, used=hasMem?(mem.TotalPhys-mem.AvailPhys)/1073741824d:null;
            try{
                if(computer==null){computer=new Computer{IsCpuEnabled=true,IsGpuEnabled=true,IsMotherboardEnabled=true};computer.Open();}
                var cpu=computer.Hardware.FirstOrDefault(h=>h.HardwareType==HardwareType.Cpu);
                var gpu=computer.Hardware.Where(h=>h.HardwareType is HardwareType.GpuAmd or HardwareType.GpuNvidia or HardwareType.GpuIntel).OrderByDescending(h=>h.Name.Contains("9070",StringComparison.OrdinalIgnoreCase)).FirstOrDefault();
                var cs=cpu==null?Array.Empty<ISensor>():All(cpu).ToArray();var gs=gpu==null?Array.Empty<ISensor>():All(gpu).ToArray();
                var others=computer.Hardware.Where(h=>h.HardwareType==HardwareType.Motherboard).SelectMany(All).ToArray();
                var cpuSensor=TemperatureSensor(cs,"Tctl/Tdie","Tctl","Tdie","CPU Package","Core Average","Core (Tdie)","CCD","CPU Core");
                string source=cpuSensor?.Name??"Non disponible";
                // Explicitly labeled motherboard CPU sensor only; never confuse it with the silicon sensor.
                if(cpuSensor==null){var socket=others.Where(s=>s.Name.Equals("CPU",StringComparison.OrdinalIgnoreCase)||s.Name.Contains("CPU Socket",StringComparison.OrdinalIgnoreCase)||s.Name.Equals("CPU Temperature",StringComparison.OrdinalIgnoreCase));cpuSensor=TemperatureSensor(socket,"CPU");if(cpuSensor!=null)source="Carte mère · "+cpuSensor.Name;}
                double? ct=cpuSensor?.Value;
                double? gt=Temperature(gs,"GPU Core","GPU Temperature","GPU Edge");
                string status=ct.HasValue&&gt.HasValue?"Capteurs CPU / GPU actifs":!ct.HasValue?(IsElevated()?"Température CPU indisponible · vérifier PawnIO":"Température CPU indisponible · tester les droits administrateur"):"Température GPU indisponible";
                return new(cpu?.Name??"CPU",ct,Find(cs,SensorType.Load,"CPU Total","Total"),gpu?.Name??"GPU",gt,Find(gs,SensorType.Load,"GPU Core","GPU D3D 3D","GPU Total"),Temperature(gs,"Hot Spot","Hotspot","Junction"),Find(others.Concat(gs),SensorType.Fan,"CPU","GPU","Fan"),used,total,status,source,Report(cs,others,cpuSensor,source));
            }catch{return new("CPU",null,null,"GPU",null,null,null,null,used,total,"Capteurs non accessibles ; RAM Windows disponible","Non disponible","Lecture des capteurs impossible.");}
        }
    }
    public void Dispose(){lock(gate){try{computer?.Close();}catch{}computer=null;}}
}
