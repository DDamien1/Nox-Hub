using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace NoxHub;
public partial class MainWindow
{
    readonly DispatcherTimer climateTimer=new(){Interval=TimeSpan.FromSeconds(30)};
    ClimateApi? climateApi;
    ClimateDeviceInfo? climateData;
    string climatePreferredDevice="";
    bool climateBusy,climateRendering,climateFresh;
    DateTimeOffset climateReadAt;
    void ClimateShowSettings(object s,RoutedEventArgs e)=>Settings.Visibility=Visibility.Visible;
    void ClimateKeyPage(object s,RoutedEventArgs e)=>OpenLink("https://home.sensibo.com/me/api","https://home.sensibo.com/me/api");
    void ClimateSetStatus(string message){ClimateStatus.Text=message;ClimateSetupStatus.Text=message;}
    void ClimateClose(){climateTimer.Stop();climateApi?.Dispose();climateApi=null;}
    void ClimateSetupEnabled(bool value){ClimateImportBtn.IsEnabled=ClimateConnectBtn.IsEnabled=ClimateDisconnectBtn.IsEnabled=value;}
    async Task ClimateRestore()
    {
        var key=ClimateSecrets.ReadOwn();
        if(!string.IsNullOrWhiteSpace(key))await ClimateLogin(key,climatePreferredDevice,false,false);
    }
    async void ClimateImport(object s,RoutedEventArgs e)
    {
        if(climateBusy)return;
        try{var (key,device)=ClimateSecrets.Import();if(string.IsNullOrWhiteSpace(key))throw new InvalidOperationException();await ClimateLogin(key,device,ClimateRemember.IsChecked==true,true);}
        catch{ClimateSetStatus("Clé Climate Control introuvable ou inaccessible. Saisis la clé Sensibo manuellement.");}
    }
    async void ClimateConnect(object s,RoutedEventArgs e)
    {
        string key=ClimateKey.Password.Trim();ClimateKey.Clear();
        if(string.IsNullOrWhiteSpace(key)){ClimateSetStatus("Saisis une clé API Sensibo.");return;}
        await ClimateLogin(key,climatePreferredDevice,ClimateRemember.IsChecked==true,true);
    }
    async Task ClimateLogin(string key,string preferred,bool store,bool explicitLogin)
    {
        if(climateBusy||closing)return;
        climateBusy=true;climateFresh=false;ClimateSetupEnabled(false);ClimateEnable(false);ClimateSetStatus("Connexion à Sensibo…");
        ClimateApi? next=null;
        try{
            next=new ClimateApi(key);var devices=await next.Devices(lifetime.Token);
            if(closing)return;
            if(devices.Length==0)throw new InvalidOperationException("Aucun climatiseur Sensibo trouvé.");
            var d=devices.FirstOrDefault(x=>x.Id==preferred)??devices[0];
            var live=await next.Read(d.Id,lifetime.Token);
            if(closing)return;
            climateApi?.Dispose();climateApi=next;next=null;
            climateData=live;climatePreferredDevice=live.Id;climateFresh=true;climateReadAt=DateTimeOffset.UtcNow;
            climateRendering=true;try{ClimateDevice.ItemsSource=devices;ClimateDevice.SelectedItem=d;}finally{climateRendering=false;}
            Save();ClimateRender();
            if(explicitLogin){try{if(store)ClimateSecrets.Save(key);else ClimateSecrets.Forget();}catch{ClimateSetupStatus.Text="Connexion réussie, mais la mémorisation de la clé a échoué.";}}
            if(ShowClimate.IsChecked==true)climateTimer.Start();
        }catch(Exception ex){if(!closing){ClimateSetStatus(ex is InvalidOperationException?ex.Message:"Connexion Sensibo impossible. Vérifie la connexion réseau.");ClimateEnable(false);}}
        finally{next?.Dispose();climateBusy=false;if(!closing){ClimateSetupEnabled(true);ClimateEnable(climateFresh);}}
    }
    void ClimateDisconnect(object s,RoutedEventArgs e)
    {
        if(climateBusy)return;climateTimer.Stop();climateApi?.Dispose();climateApi=null;climateData=null;climateFresh=false;
        try{ClimateSecrets.Forget();ClimateSetStatus("Sensibo déconnecté");}catch{ClimateSetStatus("Déconnecté ; impossible d’effacer la clé mémorisée.");}
        ClimateControls.Visibility=Visibility.Collapsed;ClimateSetupBtn.Visibility=Visibility.Visible;ClimateEnable(false);
    }
    void ClimateEnable(bool enable)
    {
        var d=climateData;
        bool active=enable&&!climateBusy&&d!=null&&d.Online&&d.HasState;
        ClimateDevice.IsEnabled=!climateBusy&&climateApi!=null;
        ClimatePower.IsEnabled=active;
        ClimateMode.IsEnabled=active&&d!.On&&d.ModeValues.Length>0;
        ClimateFan.IsEnabled=active&&d!.On&&d.Options("fanLevels").Length>0;
        ClimateSwing.IsEnabled=active&&d!.On&&d.Options("swing").Length>0;
        ClimateMinus.IsEnabled=active&&d!.On&&d.Step(-1).HasValue;
        ClimatePlus.IsEnabled=active&&d!.On&&d.Step(1).HasValue;
        ClimateReload.IsEnabled=!climateBusy;
    }
    static void FillClimate(ComboBox box,string[] values,string selected)
    {
        var choices=values.Select(x=>new ClimateChoice(x,ClimateDeviceInfo.Label(x))).ToArray();box.ItemsSource=choices;box.SelectedItem=choices.FirstOrDefault(x=>x.Value==selected);
    }
    void ClimateRender()
    {
        var d=climateData;if(d==null)return;
        ClimateControls.Visibility=Visibility.Visible;ClimateSetupBtn.Visibility=Visibility.Collapsed;
        climateRendering=true;try{
            ClimatePowerState.Text=!d.Online?"Hors ligne":d.On?"En marche · "+ClimateDeviceInfo.Label(d.Mode):"À l’arrêt";
            ClimatePowerState.Foreground=new SolidColorBrush(Color.FromRgb(d.On?(byte)39:(byte)167,d.On?(byte)226:(byte)125,d.On?(byte)238:(byte)249));
            ClimatePower.BorderBrush=ClimatePowerState.Foreground;
            ClimateTarget.Text=d.Target.HasValue?$"{d.Target:0.#} °{d.Unit}":"— °";
            ClimateRoom.Text="Ambiante "+(d.Room.HasValue?$"{d.Room:F1} °C":"—")+" · Humidité "+(d.Humidity.HasValue?$"{d.Humidity:0} %":"—");
            FillClimate(ClimateMode,d.ModeValues,d.Mode);FillClimate(ClimateFan,d.Options("fanLevels"),d.Fan);FillClimate(ClimateSwing,d.Options("swing"),d.Swing);
            ClimateSetStatus((d.Online?"Sensibo · ":"Appareil hors ligne · ")+d.Name+" · "+climateReadAt.ToLocalTime().ToString("HH:mm"));
        }finally{climateRendering=false;}
        ClimateEnable(climateFresh);
    }
    async Task ClimateRefresh()
    {
        if(climateBusy||closing||climateApi==null||climatePreferredDevice==""||ShowClimate.IsChecked!=true)return;
        climateBusy=true;ClimateEnable(false);
        try{climateData=await climateApi.Read(climatePreferredDevice,lifetime.Token);if(closing)return;climateFresh=true;climateReadAt=DateTimeOffset.UtcNow;ClimateRender();}
        catch(Exception ex){climateFresh=false;if(!closing)ClimateSetStatus(ex is InvalidOperationException?ex.Message:"Connexion Sensibo perdue · dernières valeurs non confirmées.");}
        finally{climateBusy=false;if(!closing)ClimateEnable(climateFresh);}
    }
    async void ClimateRefreshClick(object s,RoutedEventArgs e)=>await ClimateRefresh();
    async void ClimateDeviceChanged(object s,SelectionChangedEventArgs e)
    {
        if(climateRendering||climateBusy||ClimateDevice.SelectedItem is not ClimateDeviceInfo d)return;
        climatePreferredDevice=d.Id;climateData=null;climateFresh=false;ClimateTarget.Text="— °";ClimatePowerState.Text="Chargement…";ClimateRoom.Text="Ambiante — · Humidité —";Save();await ClimateRefresh();
    }
    async Task ClimateChange(string field,object value)
    {
        if(climateBusy||closing||climateApi==null||climateData==null||!climateFresh||!climateData.Online)return;
        string id=climatePreferredDevice;climateBusy=true;ClimateEnable(false);ClimateSetStatus("Envoi de la commande…");
        try{
            var fresh=await climateApi.Read(id,lifetime.Token);
            if(!fresh.Online)throw new InvalidOperationException("Climatiseur hors ligne.");
            if(field!="on"&&!fresh.On)throw new InvalidOperationException("Allume le climatiseur avant de modifier ses réglages.");
            if(field=="mode"&&!fresh.ModeValues.Contains((string)value))throw new InvalidOperationException("Mode non pris en charge.");
            if(field=="fanLevel"&&!fresh.Options("fanLevels").Contains((string)value))throw new InvalidOperationException("Vitesse non prise en charge.");
            if(field=="swing"&&!fresh.Options("swing").Contains((string)value))throw new InvalidOperationException("Oscillation non prise en charge.");
            if(field=="targetTemperature"){
                var step=fresh.Step((int)value);
                if(!step.HasValue)throw new InvalidOperationException("Aucune consigne disponible dans ce sens.");
                value=step.Value;
            }
            await climateApi.Set(id,field,value,lifetime.Token);
            climateData=await climateApi.Read(id,lifetime.Token);if(closing)return;climateFresh=true;climateReadAt=DateTimeOffset.UtcNow;ClimateRender();
        }catch(Exception ex){climateFresh=false;if(!closing)ClimateSetStatus(ex is InvalidOperationException?ex.Message:"Commande non confirmée. Actualise avant de réessayer.");}
        finally{climateBusy=false;if(!closing)ClimateEnable(climateFresh);}
    }
    async void ClimateTogglePower(object s,RoutedEventArgs e){if(climateData!=null)await ClimateChange("on",!climateData.On);}
    async void ClimateTempMinus(object s,RoutedEventArgs e)=>await ClimateChange("targetTemperature",-1);
    async void ClimateTempPlus(object s,RoutedEventArgs e)=>await ClimateChange("targetTemperature",1);
    async void ClimateModeChanged(object s,SelectionChangedEventArgs e){if(!climateRendering&&ClimateMode.SelectedItem is ClimateChoice c&&c.Value!=climateData?.Mode)await ClimateChange("mode",c.Value);}
    async void ClimateFanChanged(object s,SelectionChangedEventArgs e){if(!climateRendering&&ClimateFan.SelectedItem is ClimateChoice c&&c.Value!=climateData?.Fan)await ClimateChange("fanLevel",c.Value);}
    async void ClimateSwingChanged(object s,SelectionChangedEventArgs e){if(!climateRendering&&ClimateSwing.SelectedItem is ClimateChoice c&&c.Value!=climateData?.Swing)await ClimateChange("swing",c.Value);}
}
