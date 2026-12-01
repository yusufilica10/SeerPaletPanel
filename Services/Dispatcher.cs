using System.Text.Json.Nodes;
using SeerPaletPanel.Models;

namespace SeerPaletPanel.Services;
public sealed class DispatcherLink(string host):IDisposable
{
    readonly SeerClient client=new(host);
    async Task<JsonObject> Request(string name,int port,ushort api,JsonObject? body=null,CancellationToken ct=default)
    {
        var reply=await client.SendAsync(new SeerEndpoint(name,port,api),body?.ToJsonString()??"",ct);
        var obj=JsonNode.Parse(reply) as JsonObject ?? throw new InvalidDataException(name+" yanıtı okunamadı.");
        if((int?)obj["ret_code"] is int code && code!=0)throw new InvalidOperationException($"{name}: {code} · {obj["err_msg"]}");
        return obj;
    }
    public async Task<double?> Battery()=> (double?)(await Request("Batarya",19204,1007))["battery_level"];
    // Robotun yürüttüğü navigasyon görevini iptal eder (robot_task_cancel_req).
    public Task Cancel()=>Request("Görev iptali",19206,3003);
    public async Task Run(Settings cfg,Leg leg,string id,CancellationToken ct)
    {
        var before=await Request("Görev durumu",19204,1020,ct:ct);
        if((int?)before["task_status"] is not (0 or 4 or 5 or 6))
            throw new InvalidOperationException("Robot hâlâ önceki bir görevi yürütüyor. Önce \"Görevi iptal et\" ile durdurun.");
        var command=leg.Operation==null ? new JsonObject() : cfg.Operation(leg.Operation);
        command["id"]=leg.Point; command["source_id"]="SELF_POSITION";command["task_id"]=id;
        await Request(leg.Title,19206,3051,command,ct);
        var until=DateTime.UtcNow.AddMinutes(10);
        bool seenActive=false;
        while(DateTime.UtcNow<until)
        {
            await Task.Delay(500,ct);
            var nav=await Request("Görev takibi",19204,1020,ct:ct);
            var returnedId=(string?)nav["task_id"];
            if(!string.IsNullOrEmpty(returnedId) && returnedId!=id)continue;
            if((string?)nav["target_id"]!=leg.Point)continue;
            var status=(int?)nav["task_status"];
            if(status is 1 or 2 or 3)seenActive=true;
            if(!seenActive && returnedId!=id)continue;
            if(status==4)return;
            if(status is 5 or 6)throw new InvalidOperationException("Robot görevi başarısız oldu veya iptal edildi.");
        }
        throw new TimeoutException("Görevin tamamlandığı 10 dakika içinde doğrulanamadı.");
    }
    public void Dispose()=>client.Dispose();
}
