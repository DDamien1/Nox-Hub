using System.Text.Json;
using NoxHub;
void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK "+name);}
using var lights=JsonDocument.Parse("""{"1":{"name":"Bureau","state":{"on":true,"bri":127,"hue":48000,"ct":300,"reachable":true}},"2":{"name":"Lampe","state":{"on":false,"bri":50,"reachable":false}},"3":{"name":"Prise","state":{"on":true,"reachable":true}}}""");
using var groups=JsonDocument.Parse("""{"1":{"name":"Chambre","type":"Room","lights":["1","2"],"state":{"any_on":true},"action":{"bri":150}},"2":{"name":"Divertissement","type":"Entertainment","lights":["1"]},"3":{"name":"Zone","type":"Zone","lights":["3"],"state":{"any_on":false}}}""");
var t=HueModel.Parse(lights.RootElement,groups.RootElement);
Check(t.Length==5,"Lights and supported room/zone groups only");
Check(t[0].Group&&t[0].Identity=="g1"&&t[0].DisplayText=="Pièce / zone · Chambre","Group display and identity");
Check(t[0].On&&t[0].Color&&t[0].White&&t[0].Brightness==150&&t[0].Reachable,"Group capabilities and state");
Check(t.Single(x=>x.Identity=="l1").Color&&t.Single(x=>x.Identity=="l1").Brightness==127,"Color light");
Check(!t.Single(x=>x.Identity=="l2").Reachable&&!t.Single(x=>x.Identity=="l2").Color,"Offline dimmable light");
Check(t.Single(x=>x.Identity=="l3").Brightness==null&&!t.Single(x=>x.Identity=="l3").White,"On/off plug");
Check(t.Single(x=>x.Identity=="g3").Brightness==null,"Group without dimming");
Check(HueModel.PrivateAddress("192.168.1.2")&&HueModel.PrivateAddress("10.0.0.1")&&HueModel.PrivateAddress("172.31.0.1"),"Private LAN");
Check(!HueModel.PrivateAddress("8.8.8.8")&&!HueModel.PrivateAddress("127.0.0.1")&&!HueModel.PrivateAddress("192.168.1.2/path")&&!HueModel.PrivateAddress("192.168.1.2:443"),"Reject non-LAN and malformed host");
using var error=JsonDocument.Parse("""[{"error":{"type":101,"description":"link button not pressed"}}]""");
bool rejected=false;try{HueModel.Check(error.RootElement);}catch(InvalidOperationException ex){rejected=ex.Message.Contains("bouton");}Check(rejected,"Pairing errors");
using var success=JsonDocument.Parse("""[{"success":{"/lights/1/state/on":true}}]""");HueModel.Check(success.RootElement);Check(true,"Valid success");
