using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace NoxHub;
internal record ClimateChoice(string Value,string Label)
{
    public string DisplayText=>Label;
    public override string ToString()=>Label;
}
internal sealed class ClimateDeviceInfo
{
    internal JsonElement Raw {get;}
    internal ClimateDeviceInfo(JsonElement raw)=>Raw=raw.ValueKind==JsonValueKind.Undefined?default:raw.Clone();
    internal static JsonElement Get(JsonElement x,string name)=>x.ValueKind==JsonValueKind.Object&&x.TryGetProperty(name,out var v)?v:default;
    internal static string Str(JsonElement x)=>x.ValueKind==JsonValueKind.String?x.GetString()??"":"";
    internal static double? Num(JsonElement x)=>x.ValueKind==JsonValueKind.Number&&x.TryGetDouble(out var v)&&double.IsFinite(v)?v:null;
    internal string Id=>Str(Get(Raw,"id"));
    public string Name {get{string n=Str(Get(Get(Raw,"room"),"name"));if(n=="")n=Str(Get(Raw,"roomName"));return n!=""?n:Id;}}
    public string DisplayText=>Name;
    public override string ToString()=>Name;
    internal JsonElement State=>Get(Raw,"acState");
    internal bool HasState=>State.ValueKind==JsonValueKind.Object&&Get(State,"on").ValueKind is JsonValueKind.True or JsonValueKind.False;
    internal bool Online=>Get(Get(Raw,"connectionStatus"),"isAlive").ValueKind!=JsonValueKind.False&&Get(Raw,"isAlive").ValueKind!=JsonValueKind.False;
    internal bool On=>Get(State,"on").ValueKind==JsonValueKind.True;
    internal string Mode=>Str(Get(State,"mode"));
    internal string Unit=>Str(Get(State,"temperatureUnit")) is string u&&u!=""?u:"C";
    internal double? Target=>Num(Get(State,"targetTemperature"));
    internal double? Room=>Num(Get(Get(Raw,"measurements"),"temperature"));
    internal double? Humidity=>Num(Get(Get(Raw,"measurements"),"humidity"));
    internal string Fan=>Str(Get(State,"fanLevel"));
    internal string Swing=>Str(Get(State,"swing"));
    JsonElement Modes=>Get(Get(Raw,"remoteCapabilities"),"modes");
    internal string[] ModeValues=>Modes.ValueKind==JsonValueKind.Object?Modes.EnumerateObject().Select(x=>x.Name).ToArray():Array.Empty<string>();
    internal string[] Options(string key){var v=Get(Get(Modes,Mode),key);return v.ValueKind==JsonValueKind.Array?v.EnumerateArray().Select(Str).Where(x=>x!="").Distinct().ToArray():Array.Empty<string>();}
    internal double[] Temps(){var v=Get(Get(Get(Get(Modes,Mode),"temperatures"),Unit),"values");return v.ValueKind==JsonValueKind.Array?v.EnumerateArray().Select(Num).Where(x=>x.HasValue).Select(x=>x!.Value).Distinct().Order().ToArray():Array.Empty<double>();}
    internal double? Step(int direction){if(!Target.HasValue)return null;var a=Temps().Where(x=>direction>0?x>Target.Value:x<Target.Value);return direction>0?a.Select(x=>(double?)x).FirstOrDefault():a.Select(x=>(double?)x).LastOrDefault();}
    internal static string Label(string x)=>x switch{"heat"=>"Chauffage","cool"=>"Climatisation","auto"=>"Automatique","dry"=>"Déshumidification","fan"=>"Ventilation","low"=>"Faible","medium"=>"Moyenne","high"=>"Forte","quiet"=>"Silencieux","turbo"=>"Turbo","stopped"=>"Arrêtée","rangeful"=>"Oscillation","fixedTop"=>"Haut","fixedBottom"=>"Bas",_=>x};
}
internal sealed class ClimateApi : IDisposable
{
    const string Root="https://home.sensibo.com/api/v2";
    const string Fields="id,room,acState,measurements,remoteCapabilities,connectionStatus";
    readonly HttpClient http;
    DateTimeOffset retryAfter;
    internal ClimateApi(string key)
    {
        if(string.IsNullOrWhiteSpace(key)||key.Contains('\r')||key.Contains('\n'))throw new InvalidOperationException("Clé Sensibo invalide.");
        http=new HttpClient(new HttpClientHandler{AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(15)};
        http.DefaultRequestHeaders.Add("X-Api-Key",key.Trim());http.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip");
    }
    async Task<JsonElement> Request(string method,string path,object? body,CancellationToken ct)
    {
        if(DateTimeOffset.UtcNow<retryAfter)throw new InvalidOperationException("Limite Sensibo atteinte : attends avant de réessayer.");
        using var request=new HttpRequestMessage(new HttpMethod(method),Root+path);
        if(body!=null)request.Content=new StringContent(JsonSerializer.Serialize(body),Encoding.UTF8,"application/json");
        using var response=await http.SendAsync(request,ct);
        if(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)throw new InvalidOperationException("Clé Sensibo refusée. Vérifie-la.");
        if((int)response.StatusCode==429){retryAfter=DateTimeOffset.UtcNow.Add(response.Headers.RetryAfter?.Delta??TimeSpan.FromMinutes(1));throw new InvalidOperationException("Limite Sensibo atteinte. Réessai différé.");}
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException("Sensibo a répondu HTTP "+(int)response.StatusCode+".");
        string content=await response.Content.ReadAsStringAsync(ct);
        if(string.IsNullOrWhiteSpace(content))return default;
        using var json=JsonDocument.Parse(content);var data=json.RootElement;
        if(ClimateDeviceInfo.Str(ClimateDeviceInfo.Get(data,"status"))=="error")throw new InvalidOperationException("Sensibo a refusé la commande.");
        var result=ClimateDeviceInfo.Get(data,"result");return result.ValueKind!=JsonValueKind.Undefined?result.Clone():default;
    }
    internal async Task<ClimateDeviceInfo[]> Devices(CancellationToken ct)
    {
        var result=await Request("GET","/users/me/pods?fields="+Fields,null,ct);
        return result.ValueKind==JsonValueKind.Array?result.EnumerateArray().Select(x=>new ClimateDeviceInfo(x)).Where(x=>x.Id!="").ToArray():Array.Empty<ClimateDeviceInfo>();
    }
    internal async Task<ClimateDeviceInfo> Read(string id,CancellationToken ct)
    {
        var result=await Request("GET","/pods/"+Uri.EscapeDataString(id)+"?fields="+Fields,null,ct);
        var d=new ClimateDeviceInfo(result);if(d.Id!=id||!d.HasState)throw new InvalidOperationException("État du climatiseur non disponible.");return d;
    }
    internal async Task Set(string id,string property,object value,CancellationToken ct)
    {
        if(property is not ("on" or "mode" or "targetTemperature" or "fanLevel" or "swing"))throw new InvalidOperationException("Commande non reconnue.");
        await Request("PATCH","/pods/"+Uri.EscapeDataString(id)+"/acStates/"+property,new{newValue=value},ct);
    }
    public void Dispose()=>http.Dispose();
}
internal static class ClimateSecrets
{
    static string Local=>Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static string Own=>Path.Combine(Local,"NoxHub","sensibo-key.bin");
    static string Existing=>Path.Combine(Local,"ClimateControl");
    static string Read(string path){byte[]? plain=null;try{plain=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);return Encoding.UTF8.GetString(plain);}finally{if(plain!=null)CryptographicOperations.ZeroMemory(plain);}}
    internal static string ReadOwn(){try{return Read(Own);}catch{return "";}}
    internal static (string key,string device) Import()
    {
        string key=Read(Path.Combine(Existing,"key.bin"));string device="";
        try{using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(Existing,"settings.json")));device=ClimateDeviceInfo.Str(ClimateDeviceInfo.Get(doc.RootElement,"DeviceId"));}catch{}
        return(key,device);
    }
    internal static void Save(string key)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Own)!);byte[] plain=Encoding.UTF8.GetBytes(key);
        try{File.WriteAllBytes(Own,ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser));}finally{CryptographicOperations.ZeroMemory(plain);}
    }
    internal static void Forget(){if(File.Exists(Own))File.Delete(Own);}
}
