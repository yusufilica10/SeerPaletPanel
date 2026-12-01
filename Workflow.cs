using System.Text.Json;
using System.Text.Json.Nodes;
namespace SeerPaletPanel;

public sealed record Settings(string Host, string Pickup, string Process, string Finished, string Operators, string Lift, string Lower)
{
    public static Settings Empty => new("","","","","","{\"operation\":\"JackLoad\"}","{\"operation\":\"JackUnload\"}");
    public static Settings Demo => new("demo","ALIM","ISLEM","MAMUL","Operatör 1=OP1\nOperatör 2=OP2","{\"operation\":\"JackLoad\"}","{\"operation\":\"JackUnload\"}");
    public Settings Barnkat1() => this with { Pickup="LM1", Process="LM2", Finished="LM4", Operators="Operatör 1=LM3>LM16\nOperatör 2=LM9" };
    // Satır biçimi: İsim=Nokta            → ürün konur, onayla tabla yükselir.
    //               İsim=Nokta>ÇıkışNoktası → varınca tabla iner (ürün bırakılır), robot çıkış noktasına çekilir.
    public Dictionary<string,(string Point,string? Exit)> Stations()
    {
        var result = new Dictionary<string,(string,string?)>(StringComparer.OrdinalIgnoreCase);
        const string error="Her operatörü ayrı satıra yazın: İsim=HaritaNoktası veya İsim=HaritaNoktası>ÇıkışNoktası. İsimler benzersiz olmalı.";
        foreach(var line in Operators.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var pair=line.Split('=',2,StringSplitOptions.TrimEntries);
            if(pair.Length!=2 || pair.Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException(error);
            var points=pair[1].Split('>',StringSplitOptions.TrimEntries);
            if(points.Length>2 || points.Any(string.IsNullOrWhiteSpace) || !result.TryAdd(pair[0],(points[0],points.Length==2 ? points[1] : null)))
                throw new InvalidDataException(error);
        }
        return result;
    }
    public JsonObject Operation(string text)
    {
        var obj=JsonNode.Parse(text) as JsonObject ?? throw new InvalidDataException("İstasyon işlemi bir JSON nesnesi olmalı.");
        if(string.IsNullOrWhiteSpace((string?)obj["operation"]) || new[]{"id","source_id","task_id"}.Any(obj.ContainsKey))
            throw new InvalidDataException("İşlem için operation gerekli. Nokta ve görev kimlikleri panel tarafından verilir.");
        return obj;
    }
    public void Validate()
    {
        if(new[]{Host,Pickup,Process,Finished}.Any(string.IsNullOrWhiteSpace) || Stations().Count==0)
            throw new InvalidDataException("Robot adresini, üç istasyonu ve en az bir operatörü tanımlayın.");
        Operation(Lift);Operation(Lower);
    }
}
public sealed record Leg(string Title,string Point,string? Operation);

// Her istasyonun varışta ne yapacağı:
//  Pickup   (1. nokta)  : varınca tabla yükselir, robot yüklü kalır.
//  Process  (2. nokta)  : varınca bekler, "Ürünü bırak" onayıyla tabla iner.
//  Operator             : varınca bekler, operatör ürünü koyunca "Ürün yüklendi" onayıyla tabla yükselir.
//  Operator + Exit      : varınca tabla iner (ürün bırakılır), robot çıkış noktasına çekilir, sonra boşta bekler.
//  Finished (dolu yer)  : varınca tabla iner.
public enum StationKind { Pickup, Process, Operator, Finished }
public enum Phase { Approach, Raise, Lower, WaitForLoad, WaitForDrop, Leave }

public sealed record Transfer(StationKind Kind, string Name, string Point, Phase Phase = Phase.Approach, string? Exit = null)
{
    public bool Waiting => Phase is Phase.WaitForLoad or Phase.WaitForDrop;
    // Robotun bu aşamada gideceği / bulunduğu nokta.
    public string Target => Phase==Phase.Leave ? Exit! : Point;
    public Leg Next(Settings settings) => Phase switch
    {
        Phase.Approach => new("İstasyona git", Point, null),
        Phase.Raise => new("Tablayı yükselt", Point, settings.Lift),
        Phase.Lower => new("Tablayı indir", Point, settings.Lower),
        Phase.Leave => new("Geri çekil", Exit!, null),
        _ => throw new InvalidOperationException("Operatör onayı bekleniyor.")
    };
    // Bir komut bittikten sonraki aşama; null = çağrı tamamlandı.
    public Transfer? Advance() => Phase switch
    {
        Phase.Approach => Kind switch
        {
            StationKind.Pickup => this with { Phase=Phase.Raise },
            StationKind.Process => this with { Phase=Phase.WaitForDrop },
            StationKind.Operator when Exit!=null => this with { Phase=Phase.Lower },
            StationKind.Operator => this with { Phase=Phase.WaitForLoad },
            _ => this with { Phase=Phase.Lower }
        },
        Phase.Lower when Exit!=null => this with { Phase=Phase.Leave },
        _ => null
    };
}

public sealed class StationBoard
{
    public Transfer? Active { get; set; }
    public string? At { get; set; }
    public bool? Lifted { get; set; }
    public List<string> History { get; set; } = [];

    public bool Start(StationKind kind,string name,string point,string? exit=null)
    {
        if (Active != null) return false;
        Active = new(kind, name, point, Exit: exit);
        Log("Çağrı · "+name+" · "+point+(exit!=null ? " → "+exit : ""));
        return true;
    }
    public void CompleteLeg()
    {
        var task = Active ?? throw new InvalidOperationException("Etkin görev bulunamadı.");
        At = task.Target;
        if (task.Phase == Phase.Raise) Lifted = true;
        if (task.Phase == Phase.Lower) Lifted = false;
        Log(At+" · "+(task.Phase switch {
            Phase.Approach=>"Robot vardı", Phase.Raise=>"Tabla yükseldi",
            Phase.Leave=>"Robot geri çekildi · ürün "+task.Point+" noktasında bırakıldı", _=>"Tabla indi" }));
        Active = task.Advance();
    }
    // Operatör onayı: bekleyen istasyonda yükseltme ya da indirme başlar.
    public bool Confirm(string point)
    {
        if (Active is not { Waiting: true } task || task.Point!=point) return false;
        Active = task with { Phase = task.Phase==Phase.WaitForLoad ? Phase.Raise : Phase.Lower };
        Log((task.Phase==Phase.WaitForLoad ? "Ürün yüklendi onayı · " : "Ürünü bırak onayı · ")+point);
        return true;
    }
    // Bağlantı kopması, hata veya iptal: görev yarıda bırakılır, kaldığı yerden devam edilmez.
    // stateUnknown: komut yarıda kaldıysa robotun konumu ve tabla durumu artık bilinmiyor.
    public void Reset(string reason,bool stateUnknown=true)
    {
        if (Active != null) Log("Görev sonlandırıldı · "+Active.Point+" · "+reason);
        Active = null;
        if (stateUnknown) { Lifted = null; At = null; }
    }
    public void Log(string text)
    {
        History.Insert(0, $"{DateTime.Now:HH:mm:ss}   {text}");
        if (History.Count > 80) History.RemoveAt(History.Count - 1);
    }
}
