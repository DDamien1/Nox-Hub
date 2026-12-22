using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace NoxHub;
internal record SpeedResult(double Download,double Upload,double Ping,double? Jitter);
internal static class OoklaResult
{
    internal static SpeedResult Parse(string output)
    {
        using var doc=JsonDocument.Parse(output.Trim());var root=doc.RootElement;
        static double Num(JsonElement e,string name)
        {
            if(!e.TryGetProperty(name,out var x)||x.ValueKind!=JsonValueKind.Number||!x.TryGetDouble(out var v)||!double.IsFinite(v)||v<0)throw new FormatException("Mesure manquante ou invalide");
            return v;
        }
        var ping=root.GetProperty("ping");double? jitter=null;if(ping.TryGetProperty("jitter",out var j)&&j.ValueKind==JsonValueKind.Number&&j.TryGetDouble(out var val)&&double.IsFinite(val)&&val>=0)jitter=val;
        // Ookla machine-readable bandwidth is bytes/second; convert to decimal megabits/second.
        return new(Num(root.GetProperty("download"),"bandwidth")*8/1_000_000,Num(root.GetProperty("upload"),"bandwidth")*8/1_000_000,Num(ping,"latency"),jitter);
    }
}
public partial class MainWindow
{
    string speedtestPath="";
    CancellationTokenSource? speedCancellation;
    void SpeedInitial(){SpeedStatus.Text=File.Exists(speedtestPath)?"Ookla CLI configuré · prêt":"Moteur Ookla · à configurer";}
    void SelectSpeedCli(object s,RoutedEventArgs e)
    {
        if(speedCancellation!=null)return;
        var dialog=new OpenFileDialog{Title="Sélectionner le CLI officiel Ookla Speedtest",Filter="Speedtest CLI (speedtest.exe)|speedtest.exe",CheckFileExists=true,Multiselect=false};
        if(dialog.ShowDialog(this)!=true)return;
        if(!Path.GetFileName(dialog.FileName).Equals("speedtest.exe",StringComparison.OrdinalIgnoreCase)){SpeedStatus.Text="Sélectionne le fichier officiel speedtest.exe.";return;}
        speedtestPath=dialog.FileName;Save();SpeedInitial();
    }
    void OpenOokla(object s,RoutedEventArgs e)=>OpenLink("https://www.speedtest.net/apps/cli","https://www.speedtest.net");
    void CancelSpeedTest(object s,RoutedEventArgs e)=>speedCancellation?.Cancel();
    async void RunSpeedTest(object s,RoutedEventArgs e)
    {
        if(speedCancellation!=null||closing||ShowNetwork.IsChecked!=true)return;
        if(!File.Exists(speedtestPath)){SpeedStatus.Text="Télécharge le CLI officiel, lance-le dans son terminal pour accepter ses conditions, puis choisis speedtest.exe.";return;}
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);speedCancellation=cts;cts.CancelAfter(TimeSpan.FromMinutes(3));
        SpeedRun.IsEnabled=false;SpeedCancel.Visibility=Visibility.Visible;SpeedStatus.Text="Mesure en cours · attention au débit…";
        DownSpeed.Text=UpSpeed.Text="—";PingSpeed.Text="Ping — ms";JitterSpeed.Text="Gigue — ms";
        Process? process=null;
        try{
            var info=new ProcessStartInfo(speedtestPath){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Path.GetDirectoryName(speedtestPath)!};
            info.ArgumentList.Add("--format=json");info.ArgumentList.Add("--progress=no");
            process=Process.Start(info)??throw new InvalidOperationException();
            process.StandardInput.Close();
            var output=process.StandardOutput.ReadToEndAsync();var errors=process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync(cts.Token);
            var stdout=await output;_ = await errors;
            if(process.ExitCode!=0)throw new InvalidOperationException("CLI indisponible : vérifie la connexion et les conditions Ookla dans le terminal.");
            var result=OoklaResult.Parse(stdout);
            if(closing)return;
            DownSpeed.Text=result.Download.ToString("0.#");UpSpeed.Text=result.Upload.ToString("0.#");PingSpeed.Text=$"Ping {result.Ping:0.#} ms";JitterSpeed.Text=result.Jitter.HasValue?$"Gigue {result.Jitter:0.#} ms":"Gigue — ms";
            SpeedStatus.Text="Ookla · mesure "+DateTime.Now.ToString("HH:mm");
        }catch(OperationCanceledException){try{if(process!=null&&!process.HasExited)process.Kill(entireProcessTree:true);}catch{}if(!closing)SpeedStatus.Text="Test annulé ou délai dépassé.";}
        catch(Exception ex){if(!closing)SpeedStatus.Text=ex is InvalidOperationException&&ex.Message.StartsWith("CLI")?ex.Message:"Test indisponible. Lance d’abord le CLI dans un terminal et accepte ses conditions si nécessaire.";}
        finally{process?.Dispose();speedCancellation=null;if(!closing){SpeedRun.IsEnabled=true;SpeedCancel.Visibility=Visibility.Collapsed;}}
    }
}
