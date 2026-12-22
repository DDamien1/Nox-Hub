using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NoxHub;
internal record HueConnection(string Address,string Fingerprint,string Key);
internal record HueTarget(string Id,string Name,bool Group,bool On,int? Brightness,bool Color,bool White,bool Reachable)
{
    public string DisplayText => (Group?"Pièce / zone · ":"Lampe · ")+Name;
    public string Identity => (Group?"g":"l")+Id;
    public override string ToString()=>DisplayText;
}
internal static class HueModel
{
    internal static JsonElement Get(JsonElement e,string key)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(key,out var v)?v:default;
    internal static string Str(JsonElement e)=>e.ValueKind==JsonValueKind.String?e.GetString()??"":"";
    internal static bool Bool(JsonElement e)=>e.ValueKind==JsonValueKind.True;
    internal static int? Num(JsonElement e)=>e.ValueKind==JsonValueKind.Number&&e.TryGetInt32(out int n)?n:null;
    internal static bool PrivateAddress(string value)
    {
        if(!IPAddress.TryParse(value,out var ip)||ip.AddressFamily!=AddressFamily.InterNetwork||ip.ToString()!=value)return false;
        var b=ip.GetAddressBytes();return b[0]==10||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==192&&b[1]==168;
    }
    internal static HueTarget[] Parse(JsonElement lights,JsonElement groups)
    {
        var result=new List<HueTarget>();var lamps=new Dictionary<string,HueTarget>();
        if(lights.ValueKind==JsonValueKind.Object)foreach(var p in lights.EnumerateObject()){
            var s=Get(p.Value,"state");var name=Str(Get(p.Value,"name"));
            var lamp=new HueTarget(p.Name,name,false,Bool(Get(s,"on")),Num(Get(s,"bri")),Num(Get(s,"hue")).HasValue||Get(s,"xy").ValueKind==JsonValueKind.Array,Num(Get(s,"ct")).HasValue,Bool(Get(s,"reachable")));
            if(name.Length>0){lamps[p.Name]=lamp;result.Add(lamp);}
        }
        if(groups.ValueKind==JsonValueKind.Object)foreach(var p in groups.EnumerateObject()){
            var type=Str(Get(p.Value,"type"));if(type!="Room"&&type!="Zone")continue;
            var ids=Get(p.Value,"lights");var members=ids.ValueKind==JsonValueKind.Array?ids.EnumerateArray().Select(x=>lamps.GetValueOrDefault(Str(x))).OfType<HueTarget>().ToArray():Array.Empty<HueTarget>();
            var action=Get(p.Value,"action");var name=Str(Get(p.Value,"name"));
            if(name.Length>0&&members.Length>0)result.Add(new(p.Name,name,true,Bool(Get(Get(p.Value,"state"),"any_on")),members.Any(x=>x.Brightness.HasValue)?Num(Get(action,"bri"))??127:null,members.Any(x=>x.Color),members.Any(x=>x.White),members.Any(x=>x.Reachable)));
        }
        return result.OrderByDescending(x=>x.Group).ThenBy(x=>x.Name).ToArray();
    }
    internal static void Check(JsonElement e)
    {
        if(e.ValueKind!=JsonValueKind.Array)return;
        foreach(var item in e.EnumerateArray()){
            var error=Get(item,"error");if(error.ValueKind==JsonValueKind.Object){
                int? code=Num(Get(error,"type"));
                throw new InvalidOperationException(code==101?"Appuie sur le bouton physique du Bridge, puis réessaie.":code==1?"Autorisation Hue refusée. Reconnecte le Bridge.":"Commande Hue refusée (code "+(code?.ToString()??"?")+").");
            }
        }
    }
}
internal sealed class HueApi:IDisposable
{
    readonly HttpClient http;readonly HueConnection connection;
    internal HueApi(HueConnection c)
    {
        if(!HueModel.PrivateAddress(c.Address)||c.Fingerprint.Length!=64)throw new InvalidOperationException("Adresse ou certificat Hue invalide.");
        connection=c;
        var handler=new HttpClientHandler{AllowAutoRedirect=false,UseProxy=false};
        handler.ServerCertificateCustomValidationCallback=(_,cert,_,_)=>cert!=null&&string.Equals(cert.GetCertHashString(HashAlgorithmName.SHA256),c.Fingerprint,StringComparison.OrdinalIgnoreCase);
        http=new(handler){BaseAddress=new Uri("https://"+c.Address+"/"),Timeout=TimeSpan.FromSeconds(7)};
    }
    internal static async Task<string[]> Discover(CancellationToken ct)
    {
        using var client=new HttpClient(){Timeout=TimeSpan.FromSeconds(8)};
        using var response=await client.GetAsync("https://discovery.meethue.com/",ct);response.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return doc.RootElement.EnumerateArray().Select(x=>HueModel.Str(HueModel.Get(x,"internalipaddress"))).Where(HueModel.PrivateAddress).Distinct().ToArray();
    }
    internal static async Task<string> Probe(string address,CancellationToken ct)
    {
        if(!HueModel.PrivateAddress(address))throw new InvalidOperationException("Saisis une adresse IPv4 locale privée du Bridge.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(7));
        using var socket=new TcpClient();await socket.ConnectAsync(address,443,timeout.Token);
        string fingerprint="";
        // Initial handshake only: no HTTP request or credential is sent before user approval.
        using var tls=new SslStream(socket.GetStream(),false,(_,cert,_,_)=>{if(cert==null)return false;fingerprint=cert.GetCertHashString(HashAlgorithmName.SHA256);return true;});
        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=address},timeout.Token);
        if(fingerprint.Length!=64)throw new InvalidOperationException("Certificat Hue introuvable.");
        return fingerprint;
    }
    async Task<JsonElement> Request(HttpMethod method,string path,object? body,CancellationToken ct)
    {
        using var req=new HttpRequestMessage(method,path);
        if(body!=null)req.Content=new StringContent(JsonSerializer.Serialize(body),Encoding.UTF8,"application/json");
        using var response=await http.SendAsync(req,ct);response.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));var value=doc.RootElement.Clone();HueModel.Check(value);return value;
    }
    internal async Task<string> Pair(CancellationToken ct)
    {
        var value=await Request(HttpMethod.Post,"api",new{devicetype="noxhub#desktop"},ct);
        if(value.ValueKind==JsonValueKind.Array)foreach(var item in value.EnumerateArray()){
            string key=HueModel.Str(HueModel.Get(HueModel.Get(item,"success"),"username"));if(key.Length>0)return key;
        }
        throw new InvalidOperationException("Le Bridge n’a pas fourni de clé.");
    }
    string Root=>"api/"+Uri.EscapeDataString(connection.Key)+"/";
    internal async Task<HueTarget[]> Read(CancellationToken ct)
    {
        var lights=await Request(HttpMethod.Get,Root+"lights",null,ct);
        var groups=await Request(HttpMethod.Get,Root+"groups",null,ct);
        if(lights.ValueKind!=JsonValueKind.Object||groups.ValueKind!=JsonValueKind.Object)throw new InvalidOperationException("Réponse Hue inattendue.");
        return HueModel.Parse(lights,groups);
    }
    internal async Task Send(HueTarget target,object body,CancellationToken ct)
    {
        var result=await Request(HttpMethod.Put,Root+(target.Group?"groups/":"lights/")+Uri.EscapeDataString(target.Id)+(target.Group?"/action":"/state"),body,ct);
        if(result.ValueKind!=JsonValueKind.Array||!result.EnumerateArray().Any(x=>HueModel.Get(x,"success").ValueKind==JsonValueKind.Object))throw new InvalidOperationException("Commande Hue non confirmée.");
    }
    public void Dispose()=>http.Dispose();
}
internal static class HueSecrets
{
    static string PathName=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NoxHub","hue-bridge.bin");
    internal static HueConnection? Read(){if(!File.Exists(PathName))return null;var plain=ProtectedData.Unprotect(File.ReadAllBytes(PathName),null,DataProtectionScope.CurrentUser);try{return JsonSerializer.Deserialize<HueConnection>(plain);}finally{CryptographicOperations.ZeroMemory(plain);}}
    internal static void Save(HueConnection c){Directory.CreateDirectory(Path.GetDirectoryName(PathName)!);var plain=JsonSerializer.SerializeToUtf8Bytes(c);try{File.WriteAllBytes(PathName,ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser));}finally{CryptographicOperations.ZeroMemory(plain);}}
    internal static void Forget(){if(File.Exists(PathName))File.Delete(PathName);}
}
