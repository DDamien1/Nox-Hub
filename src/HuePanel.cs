using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
namespace NoxHub;
public partial class MainWindow
{
    readonly DispatcherTimer hueTimer=new(){Interval=TimeSpan.FromSeconds(10)};
    HueApi? hueApi;HueTarget[] hueTargets=Array.Empty<HueTarget>();
    string hueSelected="";bool hueBusy,hueRendering,hueFresh;
    void HueStatusSet(string message){HueStatus.Text=message;}
    void CollapseHue(object s,RoutedEventArgs e)=>Collapse(HueBody,s);
    void HueClose(){hueTimer.Stop();hueApi?.Dispose();hueApi=null;}
    void HueEnable(){
        bool enabled=!hueBusy&&!closing&&ShowHue.IsChecked==true;
        HueDiscoverBtn.IsEnabled=HuePairBtn.IsEnabled=HueForgetBtn.IsEnabled=enabled;
        HueAddress.IsEnabled=enabled;HueReload.IsEnabled=enabled&&hueApi!=null;
        HueDevice.IsEnabled=enabled&&hueFresh;
        var t=HueDevice.SelectedItem as HueTarget;
        bool active=enabled&&hueFresh&&t?.Reachable==true;
        HuePower.IsEnabled=active;HueDimDown.IsEnabled=HueDimUp.IsEnabled=active&&t?.Brightness!=null;
        HueColors.IsEnabled=active&&t?.Color==true;HueWhites.IsEnabled=active&&t?.White==true;
    }
    void HueRender(HueTarget[] targets){
        hueTargets=targets;hueFresh=true;hueRendering=true;
        try{HueDevice.ItemsSource=targets;HueDevice.SelectedItem=targets.FirstOrDefault(x=>x.Identity==hueSelected)??targets.FirstOrDefault();if(HueDevice.SelectedItem is HueTarget t)hueSelected=t.Identity;}
        finally{hueRendering=false;}HueControls.Visibility=Visibility.Visible;
        HueStatusSet(targets.Length==0?"Bridge connecté · aucune lampe ni pièce.":$"Bridge connecté · {targets.Count(x=>!x.Group)} lampe(s) · {DateTime.Now:HH:mm:ss}");HueRenderTarget();HueEnable();
    }
    void HueRenderTarget(){
        var t=HueDevice.SelectedItem as HueTarget;
        HueState.Text=t==null?"Aucun éclairage":!t.Reachable?"Hors ligne":t.On?(t.Group?"Au moins une lampe allumée":"Allumée"):"Éteint";
        HuePower.Content=t?.On==true?"Éteindre":"Allumer";HueBrightness.Text=t?.Brightness is int n?$"{Math.Round(n*100.0/254)} %":"—";
        HueColorOptions.Visibility=t?.Color==true||t?.White==true?Visibility.Visible:Visibility.Collapsed;
        HueEnable();
    }
    void HueDeviceChanged(object s,SelectionChangedEventArgs e){if(hueRendering)return;if(HueDevice.SelectedItem is HueTarget t){hueSelected=t.Identity;Save();}HueRenderTarget();}
    async Task HueRestore(){
        if(hueBusy||closing||ShowHue.IsChecked!=true)return;
        hueBusy=true;HueEnable();
        try{var c=HueSecrets.Read();if(c==null)return;HueAddress.Text=c.Address;hueApi?.Dispose();hueApi=new HueApi(c);var targets=await hueApi.Read(lifetime.Token);if(!closing){HueRender(targets);HueSetup.Visibility=Visibility.Collapsed;}}
        catch(Exception ex){if(!closing)HueStatusSet(HueError(ex));}
        finally{hueBusy=false;if(!closing){HueEnable();if(hueApi!=null&&ShowHue.IsChecked==true)hueTimer.Start();}}
    }
    static string HueError(Exception ex)=>ex is InvalidOperationException?ex.Message:"Bridge indisponible : vérifie l’adresse, le réseau ou reconnecte-le si son certificat a changé.";
    async void HueDiscoverClick(object s,RoutedEventArgs e){
        if(hueBusy)return;hueBusy=true;HueEnable();HueStatusSet("Recherche du Bridge…");
        try{var addresses=await HueApi.Discover(lifetime.Token);if(closing)return;
            if(addresses.Length==1){HueAddress.Text=addresses[0];HueStatusSet("Bridge détecté. Vérifie son adresse et connecte-le.");}
            else if(addresses.Length>1){HueStatusSet("Plusieurs Bridges : "+string.Join(" · ",addresses)+". Saisis l’adresse souhaitée.");}
            else HueStatusSet("Aucun Bridge détecté. Saisis son IP depuis l’application Hue.");
        }catch{if(!closing)HueStatusSet("Détection indisponible. Saisis l’IP du Bridge manuellement.");}
        finally{hueBusy=false;if(!closing)HueEnable();}
    }
    async void HuePairClick(object s,RoutedEventArgs e){
        if(hueBusy||closing)return;hueBusy=true;HueEnable();string address=HueAddress.Text.Trim();
        HueApi? next=null;
        try{
            HueStatusSet("Vérification du Bridge…");string fingerprint=await HueApi.Probe(address,lifetime.Token);if(closing||ShowHue.IsChecked!=true)return;
            if(MessageBox.Show(this,"Vérifie que "+address+" est bien l’adresse de ton Bridge dans l’application Hue.\n\nEmpreinte SHA-256 : "+fingerprint+"\n\nAccepter ce certificat local ? Ensuite, appuie sur le bouton physique du Bridge puis confirme.","NOX Hub · Philips Hue",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes){HueStatusSet("Connexion annulée.");return;}
            if(MessageBox.Show(this,"Appuie maintenant sur le bouton physique du Bridge, puis clique sur OK.","Associer le Bridge",MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK){HueStatusSet("Connexion annulée.");return;}
            var pending=new HueConnection(address,fingerprint,"");using var pairing=new HueApi(pending);string key=await pairing.Pair(lifetime.Token);
            var connection=pending with{Key=key};next=new HueApi(connection);var targets=await next.Read(lifetime.Token);if(closing)return;
            hueApi?.Dispose();hueApi=next;next=null;HueRender(targets);HueSetup.Visibility=Visibility.Collapsed;try{HueSecrets.Save(connection);}catch{HueStatusSet("Connecté, mais la mémorisation chiffrée a échoué.");}Save();
        }catch(Exception ex){if(!closing)HueStatusSet(HueError(ex));}
        finally{next?.Dispose();hueBusy=false;if(!closing){HueEnable();if(hueApi!=null&&ShowHue.IsChecked==true)hueTimer.Start();}}
    }
    void HueForgetClick(object s,RoutedEventArgs e){
        if(hueBusy)return;HueClose();hueFresh=false;hueTargets=Array.Empty<HueTarget>();HueControls.Visibility=Visibility.Collapsed;HueSetup.Visibility=Visibility.Visible;HueDevice.ItemsSource=null;
        try{HueSecrets.Forget();HueStatusSet("Bridge déconnecté de NOX Hub.");}catch{HueStatusSet("Impossible d’effacer la clé locale.");}HueEnable();
    }
    void HueShowSetup(object s,RoutedEventArgs e)=>HueSetup.Visibility=HueSetup.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
    async void HueRefreshClick(object s,RoutedEventArgs e)=>await HueRefresh();
    async Task HueRefresh(){
        if(hueBusy||closing||hueApi==null||ShowHue.IsChecked!=true)return;
        hueBusy=true;HueEnable();
        try{var targets=await hueApi.Read(lifetime.Token);if(!closing)HueRender(targets);}
        catch(Exception ex){if(!closing){hueFresh=false;HueStatusSet(HueError(ex));}}
        finally{hueBusy=false;if(!closing)HueEnable();}
    }
    async Task HueCommand(object command){
        if(hueBusy||closing||!hueFresh||hueApi==null||ShowHue.IsChecked!=true||HueDevice.SelectedItem is not HueTarget t||!t.Reachable)return;
        hueBusy=true;HueEnable();
        try{await hueApi.Send(t,command,lifetime.Token);await Task.Delay(t.Group?1000:350,lifetime.Token);var targets=await hueApi.Read(lifetime.Token);if(!closing)HueRender(targets);}
        catch(Exception ex){if(!closing){hueFresh=false;HueStatusSet(HueError(ex));}}
        finally{hueBusy=false;if(!closing)HueEnable();}
    }
    async void HuePowerClick(object s,RoutedEventArgs e){if(HueDevice.SelectedItem is HueTarget t)await HueCommand(new{on=!t.On});}
    async void HueDimClick(object s,RoutedEventArgs e){if(HueDevice.SelectedItem is HueTarget t&&t.Brightness is int b&&s is Button button)await HueCommand(new{bri=Math.Clamp(b+(button==HueDimUp?25:-25),1,254)});}
    async void HuePresetClick(object s,RoutedEventArgs e){
        if(s is not Button b||HueDevice.SelectedItem is not HueTarget t)return;
        if(b.Tag is string tag){if(tag=="warm"&&t.White)await HueCommand(new{on=true,ct=370});else if(tag=="cool"&&t.White)await HueCommand(new{on=true,ct=220});else if(t.Color&&int.TryParse(tag,out int hue))await HueCommand(new{on=true,hue,sat=220});}
    }
}
