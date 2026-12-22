using System.Text.Json;
using NoxHub;
var fixture = """
{"id":"test","room":{"name":"Bureau"},"connectionStatus":{"isAlive":true},"measurements":{"temperature":21.4,"humidity":45},"acState":{"on":true,"mode":"heat","targetTemperature":22,"temperatureUnit":"C","fanLevel":"auto","swing":"stopped"},"remoteCapabilities":{"modes":{"heat":{"temperatures":{"C":{"values":[19,20,22,25]}},"fanLevels":["auto","low"],"swing":["stopped","rangeful"]},"cool":{}}}}
""";
void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK "+name);}
using(var doc=JsonDocument.Parse(fixture)){
  var d=new ClimateDeviceInfo(doc.RootElement);
  Check(d.Id=="test"&&d.Name=="Bureau"&&d.HasState&&d.On&&d.Online,"Device state");
  Check(d.Target==22&&d.Room==21.4&&d.Humidity==45,"Measurements");
  Check(d.ModeValues.SequenceEqual(new[]{"heat","cool"}),"Capabilities modes");
  Check(d.Step(-1)==20&&d.Step(1)==25,"Temperature steps are device-specific");
  Check(d.Options("fanLevels").SequenceEqual(new[]{"auto","low"}),"Fan levels");
  Check(d.Options("swing").Contains("rangeful"),"Swing");
}
using(var doc=JsonDocument.Parse("{}")){
  var d=new ClimateDeviceInfo(doc.RootElement);
  Check(!d.HasState&&d.Target==null&&d.Step(1)==null&&d.ModeValues.Length==0,"Missing values remain unavailable");
}
using(var doc=JsonDocument.Parse(fixture.Replace("\"isAlive\":true","\"isAlive\":false"))){Check(!new ClimateDeviceInfo(doc.RootElement).Online,"Offline state");}

var speed=OoklaResult.Parse("""{"ping":{"latency":12.5,"jitter":1.2},"download":{"bandwidth":100000000},"upload":{"bandwidth":62500000}}""");
Check(speed.Download==800&&speed.Upload==500&&speed.Ping==12.5&&speed.Jitter==1.2,"Ookla bytes/s to Mbit/s");
var noJitter=OoklaResult.Parse("""{"ping":{"latency":12},"download":{"bandwidth":1000000},"upload":{"bandwidth":2000000}}""");
Check(noJitter.Jitter==null&&noJitter.Download==8&&noJitter.Upload==16,"Optional jitter");
bool malformed=false;try{OoklaResult.Parse("""{"ping":{"latency":-1},"download":{"bandwidth":100},"upload":{"bandwidth":100}}""");}catch(FormatException){malformed=true;}
Check(malformed,"Reject invalid speed test values");

var choice=new ClimateChoice("heat","Chauffage");
Check(choice.ToString()=="Chauffage"&&choice.DisplayText=="Chauffage","Selected choice readable");
using(var doc=JsonDocument.Parse(fixture)){var d=new ClimateDeviceInfo(doc.RootElement);Check(d.DisplayText=="Bureau"&&d.ToString()=="Bureau","Device readable");}
