using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace NoxHub;
public partial class MainWindow:Window
{
    // The phase is derived only from the main ScrollViewer position; there is no animation clock.
    readonly Color[] neonPalette={Color.FromRgb(239,75,201),Color.FromRgb(167,125,249),Color.FromRgb(39,226,238)};
    LinearGradientBrush? neonScrollBrush;
    double neonLastPhase=-1;
    readonly WindowsMusic local=new();readonly SpotifyConnect spotify=new();readonly Sensors sensors=new();
    readonly DispatcherTimer musicTimer=new(){Interval=TimeSpan.FromSeconds(2)}, sensorTimer=new(){Interval=TimeSpan.FromSeconds(2)};
    readonly CancellationTokenSource lifetime=new();
    string lastSensorReport="Pas encore de données.";
    bool initialized,busyMusic,busyHardware,seeking,commandBusy,closing;
    readonly string configPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NoxHub","settings.json");
    record Prefs(double Left,double Top,double Width,double Height,bool Topmost,double Opacity,string SpotifyId,string ClimateDeviceId,bool? ShowClimate=null,bool? ShowSpotify=null,bool? ShowSystem=null,bool? ShowNetwork=null,string? SpeedtestPath=null,bool? ShowHue=null,string? HueSelected=null);
    public MainWindow(){
        InitializeComponent();
        if(Application.Current.TryFindResource("NeonFlow") is LinearGradientBrush initial)
        {
            neonScrollBrush=initial.Clone();
            Resources["NeonFlow"]=neonScrollBrush;
        }
        musicTimer.Tick+=async (_,_)=>await RefreshMusic();sensorTimer.Tick+=async (_,_)=>await RefreshHardware();climateTimer.Tick+=async (_,_)=>await ClimateRefresh();hueTimer.Tick+=async (_,_)=>await HueRefresh();
    }
    void NeonScrollChanged(object sender,ScrollChangedEventArgs e)
    {
        if(neonScrollBrush==null||!ReferenceEquals(e.OriginalSource,HubScroll))return;
        double range=HubScroll.ScrollableHeight;
        double phase=range>0?Math.Clamp(HubScroll.VerticalOffset/range,0,1)*2:0;
        if(Math.Abs(phase-neonLastPhase)<.00001)return;
        neonLastPhase=phase;
        int offset=(int)Math.Floor(phase);
        double t=phase-offset;
        for(int i=0;i<neonScrollBrush.GradientStops.Count;i++)
        {
            var a=neonPalette[(i+offset)%neonPalette.Length];
            var b=neonPalette[(i+offset+1)%neonPalette.Length];
            byte Blend(byte x,byte y)=>(byte)Math.Round(x+(y-x)*t);
            neonScrollBrush.GradientStops[i].Color=Color.FromRgb(Blend(a.R,b.R),Blend(a.G,b.G),Blend(a.B,b.B));
        }
    }
    async void OnLoaded(object sender,RoutedEventArgs e)
    {
        var wa=SystemParameters.WorkArea;Left=wa.Right-Width-18;Top=wa.Top+18;Height=Math.Min(Height,wa.Height-36);
        try{if(File.Exists(configPath)){var p=JsonSerializer.Deserialize<Prefs>(File.ReadAllText(configPath));if(p!=null){Width=Math.Clamp(p.Width,320,650);Height=Math.Clamp(p.Height,460,Math.Max(460,wa.Height));Left=Math.Clamp(p.Left,wa.Left,Math.Max(wa.Left,wa.Right-Width));Top=Math.Clamp(p.Top,wa.Top,Math.Max(wa.Top,wa.Bottom-Height));TopCheck.IsChecked=p.Topmost;GlassSlider.Value=p.Opacity;SpotifyId.Text=p.SpotifyId;climatePreferredDevice=p.ClimateDeviceId??"";ShowClimate.IsChecked=p.ShowClimate??true;ShowSpotify.IsChecked=p.ShowSpotify??true;ShowSystem.IsChecked=p.ShowSystem??true;ShowNetwork.IsChecked=p.ShowNetwork??true;speedtestPath=p.SpeedtestPath??"";ShowHue.IsChecked=p.ShowHue??true;hueSelected=p.HueSelected??"";}}}catch{}
        try{using var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");StartupCheck.IsChecked=key?.GetValue("NoxHub")!=null;}catch{}
        initialized=true;ApplySettings();ApplyModules();SpeedInitial();await Task.WhenAll(ShowSpotify.IsChecked==true?RefreshMusic():Task.CompletedTask,ShowSystem.IsChecked==true?RefreshHardware():Task.CompletedTask,ShowClimate.IsChecked==true?ClimateRestore():Task.CompletedTask,ShowHue.IsChecked==true?HueRestore():Task.CompletedTask);
    }
    void ApplySettings(){Topmost=TopCheck.IsChecked==true;Frame.Background=new SolidColorBrush(Color.FromArgb((byte)(GlassSlider.Value*2.55),13,11,20));}
    void SettingsChanged(object sender,RoutedEventArgs e){if(initialized)ApplySettings();}
    void Save(){try{Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);File.WriteAllText(configPath,JsonSerializer.Serialize(new Prefs(Left,Top,Width,Height,Topmost,GlassSlider.Value,SpotifyId.Text.Trim(),climatePreferredDevice,ShowClimate.IsChecked,ShowSpotify.IsChecked,ShowSystem.IsChecked,ShowNetwork.IsChecked,speedtestPath,ShowHue.IsChecked,hueSelected)));}catch{}}
    void StartupChanged(object sender,RoutedEventArgs e)
    {
        if(!initialized)return;
        try{using var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if(StartupCheck.IsChecked==true){string path=Environment.ProcessPath??throw new InvalidOperationException();key.SetValue("NoxHub","\""+path+"\"");}else key.DeleteValue("NoxHub",false);
        }catch{MessageBox.Show("Impossible de modifier le démarrage automatique.","NOX Hub");}
    }
    void OnClosing(object? sender,CancelEventArgs e){closing=true;Save();musicTimer.Stop();sensorTimer.Stop();lifetime.Cancel();ClimateClose();HueClose();speedCancellation?.Cancel();spotify.Dispose();_ = Task.Run(sensors.Dispose);}
    void DragHeader(object s,MouseButtonEventArgs e){if(e.ChangedButton==MouseButton.Left&&e.ButtonState==MouseButtonState.Pressed&&e.OriginalSource is DependencyObject d){while(d!=null){if(d is Button)return;d=VisualTreeHelper.GetParent(d);}try{DragMove();}catch{}}}
    void ToggleSettings(object s,RoutedEventArgs e){Settings.Visibility=Settings.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;if(Settings.Visibility==Visibility.Collapsed)Save();}
    void CloseWindow(object s,RoutedEventArgs e)=>Close();
    void Minimize(object s,RoutedEventArgs e)=>WindowState=WindowState.Minimized;
    static void Collapse(FrameworkElement element,object sender){element.Visibility=element.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;if(sender is Button b)b.Content=element.Visibility==Visibility.Visible?"−":"+";}
    void CollapseClimate(object s,RoutedEventArgs e)=>Collapse(ClimateBody,s);
    void CollapseNetwork(object s,RoutedEventArgs e)=>Collapse(NetworkBody,s);
    void CollapseMusic(object s,RoutedEventArgs e)=>Collapse(MusicBody,s);
    void CollapseHardware(object s,RoutedEventArgs e)=>Collapse(HardwareBody,s);
    void ApplyModules()
    {
        ClimateCard.Visibility=ShowClimate.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        SpotifyCard.Visibility=ShowSpotify.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        SystemCard.Visibility=ShowSystem.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        NetworkCard.Visibility=ShowNetwork.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        HueCard.Visibility=ShowHue.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        if(ShowHue.IsChecked==true&&hueApi!=null)hueTimer.Start();else hueTimer.Stop();HueEnable();
        if(ShowSpotify.IsChecked==true)musicTimer.Start();else musicTimer.Stop();
        if(ShowSystem.IsChecked==true)sensorTimer.Start();else sensorTimer.Stop();
        if(ShowClimate.IsChecked==true&&climateApi!=null)climateTimer.Start();else climateTimer.Stop();
        if(ShowNetwork.IsChecked!=true)speedCancellation?.Cancel();
    }
    async void ModulesChanged(object s,RoutedEventArgs e)
    {
        if(!initialized)return;ApplyModules();Save();
        if(s==ShowHue&&ShowHue.IsChecked==true){if(hueApi==null)await HueRestore();else await HueRefresh();}
        if(s==ShowClimate&&ShowClimate.IsChecked==true){if(climateApi==null)await ClimateRestore();else await ClimateRefresh();}
        if(s==ShowSpotify&&ShowSpotify.IsChecked==true)await RefreshMusic();
        if(s==ShowSystem&&ShowSystem.IsChecked==true)await RefreshHardware();
    }
    static string Time(double s)=>TimeSpan.FromSeconds(Math.Max(0,s)).ToString(s>=3600?@"h\:mm\:ss":@"m\:ss");
    async Task RefreshMusic()
    {
        if(busyMusic||closing||commandBusy||ShowSpotify.IsChecked!=true)return;busyMusic=true;
        try{
            bool remote=spotify.Connected;var song=remote?await spotify.Read():await local.Read();
            if(closing)return;
            if(song==null){Track.Text="Aucun morceau";Artist.Text=remote?"Lance Spotify sur un appareil":"Lance l’application Spotify";Album.Text="";AlbumArt.Source=null;MusicStatus.Text=remote?"Spotify Connect · aucun lecteur actif":"Mode local · aucune session Spotify";PrevBtn.IsEnabled=NextBtn.IsEnabled=PlayBtn.IsEnabled=false;TrackPosition.IsEnabled=false;Elapsed.Text=Duration.Text="--:--";if(!seeking)TrackPosition.Value=0;RemoteVolume.Visibility=Visibility.Collapsed;return;}
            Track.Text=song.Title;Artist.Text=song.Artist;Album.Text=song.Album;AlbumArt.Source=song.Art;MusicStatus.Text=song.Device+(song.Playing?" · lecture":" · pause");PlayBtn.Content=song.Playing?"Ⅱ":"▶";PrevBtn.IsEnabled=NextBtn.IsEnabled=PlayBtn.IsEnabled=true;
            TrackPosition.IsEnabled=song.Duration>0;
            if(!seeking){TrackPosition.Maximum=Math.Max(1,song.Duration);TrackPosition.Value=Math.Clamp(song.Position,0,TrackPosition.Maximum);}
            Elapsed.Text=Time(song.Position);Duration.Text=song.Duration>0?Time(song.Duration):"--:--";
            RemoteVolume.Visibility=remote&&song.Volume.HasValue?Visibility.Visible:Visibility.Collapsed;if(song.Volume.HasValue&&!Volume.IsMouseCaptureWithin)Volume.Value=song.Volume.Value;
        }catch(Exception ex){if(!closing){MusicStatus.Text=ex is InvalidOperationException?ex.Message:"Lecteur Spotify indisponible";PrevBtn.IsEnabled=NextBtn.IsEnabled=PlayBtn.IsEnabled=false;TrackPosition.IsEnabled=false;RemoteVolume.Visibility=Visibility.Collapsed;}}
        finally{busyMusic=false;}
    }
    async Task MusicCommand(string action,double value=0)
    {
        if(commandBusy||closing)return;commandBusy=true;
        try{bool ok=spotify.Connected?await spotify.Send(action,value):await local.Send(action,value);if(!ok)MusicStatus.Text="Commande non disponible sur ce lecteur";}
        catch{MusicStatus.Text="La commande n’a pas abouti";}
        finally{commandBusy=false;}
        await Task.Delay(350);await RefreshMusic();
    }
    async void Previous(object s,RoutedEventArgs e)=>await MusicCommand("previous");
    async void Next(object s,RoutedEventArgs e)=>await MusicCommand("next");
    async void PlayPause(object s,RoutedEventArgs e)=>await MusicCommand("toggle");
    void SeekStart(object s,MouseButtonEventArgs e)=>seeking=true;
    async void SeekEnd(object s,MouseButtonEventArgs e){seeking=false;if(TrackPosition.IsEnabled)await MusicCommand("seek",TrackPosition.Value);}
    async void VolumeChanged(object s,MouseButtonEventArgs e)=>await MusicCommand("volume",Volume.Value);
    async void ConnectSpotify(object s,RoutedEventArgs e)
    {
        if(s is Button btn)btn.IsEnabled=false;
        try{MusicStatus.Text="Autorisation Spotify dans le navigateur…";await spotify.Connect(SpotifyId.Text.Trim(),lifetime.Token);Save();MusicStatus.Text="Spotify Connect autorisé";}
        catch(OperationCanceledException){MusicStatus.Text="Connexion annulée ou expirée";}
        catch(Exception ex){MusicStatus.Text=ex is InvalidOperationException?ex.Message:"Connexion Spotify impossible. Vérifie le Client ID et l’URI.";}
        finally{if(s is Button b)b.IsEnabled=true;}
        await RefreshMusic();
    }
    async void DisconnectSpotify(object s,RoutedEventArgs e){spotify.Disconnect();await RefreshMusic();}
    async Task RefreshHardware()
    {
        if(busyHardware||closing||ShowSystem.IsChecked!=true)return;busyHardware=true;
        try{var data=await Task.Run(sensors.Read);if(closing)return;
            HardwareStatus.Text=data.Status;HardwareElevate.Visibility=data.CpuTemp==null&&!Sensors.IsElevated()?Visibility.Visible:Visibility.Collapsed;CpuSensorLabel.Text="Source CPU : "+data.CpuSensor;lastSensorReport=data.Report;CpuName.Text=data.CpuName;GpuName.Text=data.GpuName;
            CpuTemp.Text=Temp(data.CpuTemp);GpuTemp.Text=Temp(data.GpuTemp);CpuLoad.Text=Load(data.CpuLoad);GpuLoad.Text=Load(data.GpuLoad);
            CpuBar.Value=data.CpuLoad??0;GpuBar.Value=data.GpuLoad??0;CpuBar.Opacity=data.CpuLoad.HasValue?1:.25;GpuBar.Opacity=data.GpuLoad.HasValue?1:.25;
            SetGauge(data.CpuTemp,CpuGauge,CpuGlow);SetGauge(data.GpuTemp,GpuGauge,GpuGlow);
            if(data.RamUsed.HasValue&&data.RamTotal>0){RamText.Text=$"{data.RamUsed:F1} / {data.RamTotal:F1} Go";RamBar.Value=100*data.RamUsed.Value/data.RamTotal!.Value;}else{RamText.Text="—";RamBar.Value=0;}
            ExtraSensors.Text="Hotspot GPU : "+Temp(data.Hotspot)+"   ·   Ventilation : "+(data.Fan.HasValue?$"{data.Fan:0} RPM":"—");
        }catch{HardwareStatus.Text="Capteurs indisponibles";}
        finally{busyHardware=false;}
    }
    void ElevateForSensors(object s,RoutedEventArgs e)
    {
        if(Sensors.IsElevated())return;
        if(MessageBox.Show("Les capteurs CPU nécessitent parfois des droits administrateur. Relancer NOX Hub avec ces droits pour cette session seulement ? Windows demandera ton accord. Ne le fais que pour une copie de confiance de NOX Hub.","NOX Hub — accès capteurs",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        Save();
        try{var exe=Environment.ProcessPath??throw new InvalidOperationException();var proc=Process.Start(new ProcessStartInfo(exe){UseShellExecute=true,Verb="runas",WorkingDirectory=AppContext.BaseDirectory});if(proc!=null){proc.Dispose();Close();}}
        catch(Win32Exception ex) when(ex.NativeErrorCode==1223){HardwareStatus.Text="Élévation annulée. NOX continue en mode standard.";}
        catch{HardwareStatus.Text="Relance impossible. NOX continue en mode standard.";}
    }
    void CopySensorDiagnostic(object s,RoutedEventArgs e)
    {
        try{Clipboard.SetText(lastSensorReport);MessageBox.Show("Diagnostic copié. Tu peux le coller dans le chat. Il contient seulement les noms et mesures des capteurs et le type de droits.", "NOX Hub");}
        catch{MessageBox.Show(lastSensorReport,"NOX Hub — Diagnostic CPU");}
    }
    static string Temp(double? v)=>v.HasValue?$"{v:0} °C":"— °C";
    static string Load(double? v)=>v.HasValue?$"{v:0} % charge":"— % charge";
    static void SetGauge(double? value,System.Windows.Shapes.Path arc,System.Windows.Shapes.Path glow)
    {
        if(value is null||value<=0||!double.IsFinite(value.Value)){arc.Data=glow.Data=Geometry.Empty;return;}
        var ratio=Math.Clamp(value.Value/110d,0d,1d);
        double angle=Math.PI*(1-ratio);
        var end=new Point(60+51*Math.Cos(angle),62-51*Math.Sin(angle));
        var geo=new StreamGeometry();
        using(var ctx=geo.Open()){ctx.BeginFigure(new Point(9,62),false,false);ctx.ArcTo(end,new Size(51,51),0,false,SweepDirection.Clockwise,true,false);}
        geo.Freeze();arc.Data=glow.Data=geo;
    }
    void OpenLink(string primary,string fallback){try{Music.Open(primary);}catch{try{Music.Open(fallback);}catch{MessageBox.Show("Impossible d’ouvrir l’application.","NOX Hub");}}}
    void OpenSpotify(object s,RoutedEventArgs e)=>OpenLink("spotify:","https://open.spotify.com");
}
