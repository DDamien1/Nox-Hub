using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace NoxHub;
internal record Song(string Title, string Artist, string Album, bool Playing, double Position, double Duration, BitmapImage? Art, string Device, int? Volume);
internal static class Music
{
    internal static BitmapImage? Decode(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0) return null;
        try { using var ms = new MemoryStream(bytes); var img = new BitmapImage(); img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad; img.DecodePixelWidth = 240; img.StreamSource = ms; img.EndInit(); img.Freeze(); return img; } catch { return null; }
    }
    internal static void Open(string uri) => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
}
internal sealed class WindowsMusic
{
    GlobalSystemMediaTransportControlsSessionManager? manager;
    GlobalSystemMediaTransportControlsSession? current;
    string lastKey = ""; BitmapImage? art;
    public async Task<Song?> Read()
    {
        manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        current = manager.GetSessions().FirstOrDefault(s => s.SourceAppUserModelId.Contains("Spotify", StringComparison.OrdinalIgnoreCase));
        if (current == null) return null;
        var p = await current.TryGetMediaPropertiesAsync();
        var timeline = current.GetTimelineProperties();
        bool playing = current.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var position = timeline.Position.TotalSeconds;
        if (playing && timeline.LastUpdatedTime != default) position += Math.Max(0, (DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalSeconds);
        var duration = Math.Max(0, (timeline.EndTime - timeline.StartTime).TotalSeconds);
        if (duration > 0) position = Math.Clamp(position, 0, duration);
        string key = p.Title + "|" + p.Artist + "|" + p.AlbumTitle;
        if (key != lastKey)
        {
            art = null; lastKey = key;
            if (p.Thumbnail != null)
            {
                try { using var stream = await p.Thumbnail.OpenReadAsync(); if (stream.Size > 0 && stream.Size < 8_000_000) { using var reader = new DataReader(stream.GetInputStreamAt(0)); var size = await reader.LoadAsync((uint)stream.Size); var bytes = new byte[size]; reader.ReadBytes(bytes); art = Music.Decode(bytes); } } catch {}
            }
        }
        return new(p.Title, p.Artist, p.AlbumTitle, playing, position, duration, art, "Spotify sur ce PC", null);
    }
    public async Task<bool> Send(string action, double value = 0)
    {
        if (current == null) return false;
        return action switch
        {
            "toggle" => await current.TryTogglePlayPauseAsync(),
            "next" => await current.TrySkipNextAsync(),
            "previous" => await current.TrySkipPreviousAsync(),
            "seek" => await current.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(value).Ticks),
            _ => false
        };
    }
}

internal sealed class SpotifyConnect : IDisposable
{
    internal const string Redirect = "http://127.0.0.1:48731/callback";
    readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(12) };
    string clientId = "", access = "", refresh = "", artUrl = "";
    DateTimeOffset expires, nextRead;
    Song? cached; DateTimeOffset cachedAt;
    BitmapImage? art;
    public bool Connected => access.Length > 0;
    public void Disconnect() { access = refresh = ""; cached = null; art = null; artUrl = ""; }
    static string B64(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+','-').Replace('/','_');
    static string Query(IEnumerable<KeyValuePair<string,string>> p) => string.Join("&", p.Select(x => Uri.EscapeDataString(x.Key) + "=" + Uri.EscapeDataString(x.Value)));
    static Dictionary<string,string> Parse(string query) => query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=',2)).Where(x=>x.Length==2).ToDictionary(x=>Uri.UnescapeDataString(x[0]),x=>Uri.UnescapeDataString(x[1].Replace("+"," ")));
    public async Task Connect(string id, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Any(ch => !char.IsAsciiLetterOrDigit(ch))) throw new InvalidOperationException("Client ID Spotify invalide.");
        clientId = id.Trim(); string verifier = B64(RandomNumberGenerator.GetBytes(64)), state = B64(RandomNumberGenerator.GetBytes(32));
        string challenge = B64(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token); cts.CancelAfter(TimeSpan.FromMinutes(3));
        using var listener = new TcpListener(IPAddress.Loopback, 48731); listener.Start();
        Music.Open("https://accounts.spotify.com/authorize?" + Query(new Dictionary<string,string>{
            ["client_id"]=clientId, ["response_type"]="code", ["redirect_uri"]=Redirect, ["state"]=state,
            ["scope"]="user-read-playback-state user-modify-playback-state user-read-currently-playing",
            ["code_challenge_method"]="S256",["code_challenge"]=challenge
        }));
        while (true)
        {
            using var conn = await listener.AcceptTcpClientAsync(cts.Token);
            using var stream = conn.GetStream(); using var reader = new StreamReader(stream, Encoding.UTF8, false, 1024, true);
            string? first = await reader.ReadLineAsync(cts.Token);
            if (first == null || !first.StartsWith("GET /callback?", StringComparison.Ordinal)) { await Respond(stream, "Requête ignorée.", cts.Token); continue; }
            var parts = first.Split(' '); if (parts.Length < 3) continue;
            var query = Parse(new Uri("http://127.0.0.1" + parts[1]).Query);
            if (!query.TryGetValue("state", out var returned) || returned != state) { await Respond(stream, "Requête non valide.", cts.Token); continue; }
            if (!query.TryGetValue("code", out var code)) { await Respond(stream, "Connexion annulée.", cts.Token); throw new InvalidOperationException("Autorisation Spotify refusée."); }
            await Respond(stream, "Connexion reçue. Retourne dans NOX Hub.", cts.Token);
            await Token(new(){["grant_type"]="authorization_code",["code"]=code,["redirect_uri"]=Redirect,["client_id"]=clientId,["code_verifier"]=verifier}, cts.Token);
            nextRead = DateTimeOffset.MinValue; cached = null; return;
        }
    }
    static async Task Respond(NetworkStream stream, string message, CancellationToken ct)
    {
        byte[] body = Encoding.UTF8.GetBytes(message);
        byte[] head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head,ct); await stream.WriteAsync(body,ct);
    }
    async Task Token(Dictionary<string,string> p,CancellationToken ct)
    {
        using var res = await http.PostAsync("https://accounts.spotify.com/api/token",new FormUrlEncodedContent(p),ct);
        if (!res.IsSuccessStatusCode) throw new InvalidOperationException("Spotify OAuth : " + (int)res.StatusCode);
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct)); var root = doc.RootElement;
        access = root.GetProperty("access_token").GetString() ?? "";
        if(root.TryGetProperty("refresh_token",out var r)) refresh = r.GetString() ?? "";
        expires = DateTimeOffset.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32() - 45);
    }
    async Task<HttpResponseMessage> Call(HttpMethod method,string path,HttpContent? content=null)
    {
        if (DateTimeOffset.UtcNow >= expires && refresh.Length>0) await Token(new(){["grant_type"]="refresh_token",["refresh_token"]=refresh,["client_id"]=clientId},CancellationToken.None);
        using var req = new HttpRequestMessage(method,"https://api.spotify.com/v1/me/player"+path);
        req.Headers.Authorization = new("Bearer",access); req.Content=content;
        return await http.SendAsync(req);
    }
    public async Task<Song?> Read()
    {
        var now = DateTimeOffset.UtcNow;
        if (now < nextRead) return cached is null ? null : cached with { Position = Math.Min(cached.Duration, cached.Position + (cached.Playing ? Math.Max(0,(now-cachedAt).TotalSeconds):0)) };
        nextRead = now.AddSeconds(15);
        using var res = await Call(HttpMethod.Get,"");
        if(res.StatusCode == HttpStatusCode.TooManyRequests){ nextRead = now.Add(res.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1)); cached=null; throw new InvalidOperationException("Quota Spotify atteint. Réessai différé."); }
        if(res.StatusCode == HttpStatusCode.NoContent){cached=null; return null;}
        if(!res.IsSuccessStatusCode){cached=null; throw new InvalidOperationException("Spotify API : "+(int)res.StatusCode);}
        using var doc=JsonDocument.Parse(await res.Content.ReadAsStringAsync());var x=doc.RootElement;
        if(!x.TryGetProperty("item",out var item)||item.ValueKind!=JsonValueKind.Object){cached=null;return null;}
        string Field(JsonElement e,string n)=>e.TryGetProperty(n,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
        double Num(JsonElement e,string n)=>e.TryGetProperty(n,out var v)&&v.ValueKind==JsonValueKind.Number?v.GetDouble():0;
        var device=x.TryGetProperty("device",out var dev)?dev:default;
        string artist="",album="",url="";
        if(item.TryGetProperty("artists",out var artists))artist=string.Join(", ",artists.EnumerateArray().Select(artistItem=>Field(artistItem,"name")));
        if(item.TryGetProperty("album",out var albumObject)){album=Field(albumObject,"name");if(albumObject.TryGetProperty("images",out var imgs)&&imgs.GetArrayLength()>0)url=Field(imgs[0],"url");}
        if(item.TryGetProperty("show",out var show)){artist=Field(show,"publisher");album=Field(show,"name");}
        if(url!=artUrl){art=null;artUrl=url;if(Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.Scheme=="https"){try{art=Music.Decode(await http.GetByteArrayAsync(uri));}catch{}}}
        int? volume=device.ValueKind==JsonValueKind.Object&&device.TryGetProperty("volume_percent",out var v)&&v.ValueKind==JsonValueKind.Number?v.GetInt32():null;
        bool playing=x.TryGetProperty("is_playing",out var b)&&b.ValueKind==JsonValueKind.True;
        cachedAt=now;cached=new(Field(item,"name"),artist,album,playing,Num(x,"progress_ms")/1000,Num(item,"duration_ms")/1000,art,device.ValueKind==JsonValueKind.Object?Field(device,"name"):"Spotify Connect",volume);
        return cached;
    }
    public async Task<bool> Send(string action,double value=0)
    {
        if(!Connected)return false;
        if(DateTimeOffset.UtcNow<nextRead && cached==null)return false;
        (HttpMethod method,string path)=action switch {
            "toggle" => (HttpMethod.Put,cached?.Playing==true?"/pause":"/play"),
            "next" => (HttpMethod.Post,"/next"), "previous" => (HttpMethod.Post,"/previous"),
            "seek" => (HttpMethod.Put,"/seek?position_ms="+(long)(value*1000)),
            "volume" => (HttpMethod.Put,"/volume?volume_percent="+(int)Math.Clamp(value,0,100)),
            _ => (HttpMethod.Get,"") };
        // Spotify requires an empty body on these operations; no user credentials in logs.
        using var res=await Call(method,path,method==HttpMethod.Put||method==HttpMethod.Post?new StringContent("",Encoding.UTF8,"application/json"):null);
        if(res.StatusCode==HttpStatusCode.TooManyRequests){nextRead=DateTimeOffset.UtcNow.Add(res.Headers.RetryAfter?.Delta??TimeSpan.FromMinutes(1));cached=null;return false;}
        if(res.IsSuccessStatusCode)nextRead=DateTimeOffset.UtcNow.AddSeconds(2);
        return res.IsSuccessStatusCode;
    }
    public void Dispose()=>http.Dispose();
}
