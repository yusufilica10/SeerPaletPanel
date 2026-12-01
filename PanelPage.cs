using System.Text.Json;
using SeerPaletPanel.Services;

namespace SeerPaletPanel;
public sealed partial class PanelPage : ContentPage
{
    Settings live;
    StationBoard board;
    bool demo = true, busy, connecting, checking, lowering;
    DispatcherLink? link;
    CancellationTokenSource? run;
    double? battery;
    readonly IDispatcherTimer heartbeat, clockTimer;

    readonly Entry address = Theme.Input(new Entry { WidthRequest=190, FontSize=18, Placeholder="Robot IP adresi", VerticalOptions=LayoutOptions.Center });
    readonly BoxView lamp = Lamp(16);
    readonly Label badge = Heading("", 14), clock = new(), connValue = Value(), batteryValue = Value(), liftValue = Value(), posValue = Value(), taskValue = Value();
    readonly Label status = Heading("", 24), detail = new(), history = new();
    readonly Border badgeFrame = new() { Padding=new Thickness(12,6), StrokeThickness=2, StrokeShape=Theme.Square, VerticalOptions=LayoutOptions.Center };
    readonly HorizontalStackLayout connectionPanel = new() { Spacing=12 }, steps = new() { Spacing=6 };
    readonly Button mode = new(), connect = new(), settings = new(), cancel = new();
    readonly Grid stations = new() { ColumnSpacing = 12, RowSpacing = 12 };
    static readonly Color Ink = Theme.Text;

    Settings Config => demo ? Settings.Demo.Barnkat1() : live;
    static string Data(string file) => Path.Combine(FileSystem.AppDataDirectory, file);
    static T Read<T>(string path,T fallback) => File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? throw new InvalidDataException("Kayıt okunamıyor.") : fallback;
    static void Write<T>(string path,T value) { File.WriteAllText(path+".tmp",JsonSerializer.Serialize(value)); File.Move(path+".tmp",path,true); }
    string BoardFile => Data((demo ? "demo" : "live") + "-stations-v3.json");
    // Açılışta yarım kalan görev asla devam ettirilmez; yalnızca olay kaydı korunur.
    StationBoard LoadBoard()
    {
        StationBoard loaded;
        try { loaded = Read(BoardFile, new StationBoard()); } catch { loaded = new StationBoard(); }
        loaded.Reset("Uygulama yeniden açıldı");
        return loaded;
    }
    void Save() => Write(BoardFile, board);

    static Label Heading(string title,int size) => new() { Text=title, FontSize=size, TextColor=Ink, FontFamily=Theme.Font, FontAttributes=FontAttributes.Bold };
    static Label Value() => new() { FontFamily=Theme.Mono, FontSize=20, FontAttributes=FontAttributes.Bold, TextColor=Ink, VerticalOptions=LayoutOptions.Center };
    static BoxView Lamp(int size) => new() { WidthRequest=size, HeightRequest=size, CornerRadius=size/2, VerticalOptions=LayoutOptions.Center };
    static Border Card(params View[] views)
    {
        var body = new VerticalStackLayout { Spacing=8 };
        foreach(var view in views) body.Add(view);
        return new Border { Content=body, Padding=16, BackgroundColor=Theme.Panel, Stroke=Theme.Edge, StrokeThickness=1, StrokeShape=Theme.Square };
    }
    // Ölçü göstergesi: küçük başlık + büyük tek satır değer.
    static Border Readout(string title,View value)
    {
        var body=new VerticalStackLayout { Spacing=4 };
        var caption=Theme.Section(title); caption.TextColor=Theme.Muted; caption.FontSize=11;
        body.Add(caption); body.Add(value);
        return new Border { Content=body, Padding=new Thickness(14,10), BackgroundColor=Theme.Field, Stroke=Theme.Edge, StrokeThickness=1, StrokeShape=Theme.Square };
    }
    void ButtonAction(Button button,string title,Func<Task> action,bool primary=false)
    {
        button.Text=title; button.MinimumHeightRequest=50; button.FontSize=15; button.FontFamily=Theme.Font;
        button.FontAttributes=FontAttributes.Bold; button.CharacterSpacing=1;
        button.CornerRadius=2; button.BorderWidth=1; button.Padding=new Thickness(16,8);
        button.BackgroundColor=primary ? Theme.Safety : Theme.Steel;
        button.BorderColor=primary ? Theme.Safety : Theme.Edge;
        button.TextColor=primary ? Theme.OnSafety : Theme.Text; button.LineBreakMode=LineBreakMode.WordWrap;
        button.PropertyChanged+=(_,e)=>{ if(e.PropertyName==nameof(IsEnabled)) button.Opacity=button.IsEnabled ? 1 : 0.3; };
        button.Clicked+=async (_,_)=>{
            try { await action(); }
            catch(Exception e) { await DisplayAlertAsync("İstasyon paneli",e.Message,"Tamam"); }
            finally { Render(); }
        };
    }

    public PanelPage()
    {
        Title="İstasyon paneli"; BackgroundColor=Theme.Bg;
        live=Read(Data("barnkat1-stations.json"),Read(Data("stations.json"),Settings.Empty).Barnkat1());
        board=LoadBoard();
        heartbeat=Dispatcher.CreateTimer(); heartbeat.Interval=TimeSpan.FromSeconds(3);
        heartbeat.Tick+=async (_,_)=>await CheckConnection();
        clockTimer=Dispatcher.CreateTimer(); clockTimer.Interval=TimeSpan.FromSeconds(1);
        clockTimer.Tick+=(_,_)=>clock.Text=DateTime.Now.ToString("dd.MM.yyyy   HH:mm:ss");
        clockTimer.Start();

        ButtonAction(mode,"",ChangeMode);
        ButtonAction(settings,"SAHA AYARLARI",EditSettings);
        ButtonAction(connect,"BAĞLAN",Connect,true);
        ButtonAction(cancel,"■  GÖREVİ İPTAL ET / ROBOTU DURDUR",CancelTask);
        cancel.BackgroundColor=cancel.BorderColor=Theme.Danger; cancel.TextColor=Colors.White;

        // Üst bar: başlık, saat, mod rozeti; altında ikaz şeridi.
        var title=new VerticalStackLayout { Spacing=2, VerticalOptions=LayoutOptions.Center };
        var titleText=Heading("İSTASYON ÇAĞRI PANELİ",26); titleText.CharacterSpacing=1.5;
        var subtitle=new Label { Text="SEER AMR  ·  PALET TAŞIMA KONTROLÜ  ·  MANUEL ÇAĞRI", FontFamily=Theme.Font, FontSize=12, CharacterSpacing=2.5, TextColor=Theme.Muted };
        title.Add(titleText); title.Add(subtitle);
        clock.FontFamily=Theme.Mono; clock.FontSize=16; clock.TextColor=Theme.Muted; clock.VerticalOptions=LayoutOptions.Center;
        badge.CharacterSpacing=2; badgeFrame.Content=badge;
        var header=new Grid { Padding=new Thickness(20,14), BackgroundColor=Theme.Header, ColumnSpacing=20,
            ColumnDefinitions={ new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) } };
        header.Add(title,0,0); header.Add(clock,1,0); header.Add(badgeFrame,2,0);
        var stripe=new BoxView { HeightRequest=8, Background=Theme.Hazard() };

        // Kumanda satırı: mod, ayarlar, robot IP.
        var ipLabel=Theme.Section("ROBOT IP"); ipLabel.VerticalOptions=LayoutOptions.Center;
        connectionPanel.Add(ipLabel); connectionPanel.Add(address); connectionPanel.Add(connect);
        address.Text=live.Host;
        var controls=new FlexLayout { Direction=Microsoft.Maui.Layouts.FlexDirection.Row, Wrap=Microsoft.Maui.Layouts.FlexWrap.Wrap,
            AlignItems=Microsoft.Maui.Layouts.FlexAlignItems.Center };
        foreach(var v in new View[]{mode,settings,connectionPanel}) { v.Margin=new Thickness(0,0,12,6); controls.Add(v); }

        // Gösterge satırı.
        var conn=new HorizontalStackLayout { Spacing=10 }; conn.Add(lamp); conn.Add(connValue);
        var gauges=new Grid { ColumnSpacing=8 };
        var readouts=new View[]{ Readout("BAĞLANTI",conn), Readout("BATARYA",batteryValue), Readout("TABLA",liftValue), Readout("SON KONUM",posValue), Readout("GÖREV",taskValue) };
        for(int i=0;i<readouts.Length;i++){ gauges.ColumnDefinitions.Add(new(GridLength.Star)); gauges.Add(readouts[i],i,0); }

        detail.TextColor=Theme.Muted; detail.FontSize=15; detail.FontFamily=Theme.Font;
        var activeCard=Card(Theme.Section("AKTİF GÖREV"),status,steps,detail,cancel);

        history.TextColor=Theme.LogText; history.FontFamily=Theme.Mono; history.FontSize=13;
        var log=new Border { Content=history, Padding=14, BackgroundColor=Theme.Console, Stroke=Theme.Edge, StrokeThickness=1, StrokeShape=Theme.Square };

        var main=new VerticalStackLayout { Padding=20,Spacing=12 };
        main.Add(controls); main.Add(gauges); main.Add(activeCard);
        main.Add(Theme.Section("İSTASYONLAR")); main.Add(stations);
        main.Add(Theme.Section("OLAY KAYDI")); main.Add(log);
        var root=new Grid { RowDefinitions={ new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) } };
        root.Add(header,0,0); root.Add(stripe,0,1); root.Add(new ScrollView { Content=main },0,2);
        Content=root; Render();
    }

    bool Connected => demo || link != null;
    // Robot hareket etmiyorsa yeni çağrı yapılabilir; onay bekleyen görev yeni çağrıyla bırakılır.
    bool CanCall => Connected && !busy;

    void Render()
    {
        var task=board.Active;
        badge.Text=demo ? "SİMÜLASYON" : "SAHA";
        var modeColor=demo ? Theme.Warn : Theme.Ok;
        badge.TextColor=modeColor; badgeFrame.Stroke=modeColor;
        mode.Text=demo ? "SAHA MODUNA GEÇ" : "SİMÜLASYONA GEÇ";
        mode.IsEnabled=!busy; settings.IsEnabled=!busy && task==null;
        connectionPanel.IsVisible=!demo;
        address.IsEnabled=!busy && link==null;
        connect.IsEnabled=!busy;
        connect.Text=link==null ? "BAĞLAN" : "BAĞLANTIYI KES";

        lamp.Color=demo ? Theme.Ok : connecting ? Theme.Warn : link==null ? Theme.Fault : Theme.Ok;
        connValue.Text=demo ? "SİMÜLASYON" : connecting ? "BAĞLANIYOR" : link==null ? "YOK" : "BAĞLI";
        connValue.TextColor=lamp.Color;
        batteryValue.Text=demo ? "—" : battery is double b ? $"%{b*100:0}" : "—";
        batteryValue.TextColor=battery is < 0.2 && !demo ? Theme.Fault : Ink;
        liftValue.Text=board.Lifted switch { true=>"▲ YUKARI", false=>"▼ AŞAĞI", _=>"? BİLİNMİYOR" };
        liftValue.TextColor=board.Lifted==null ? Theme.Warn : Ink;
        posValue.Text=board.At ?? "—";
        taskValue.Text=lowering ? "TABLA İNİYOR" : task==null ? "BOŞTA" : busy ? "ÇALIŞIYOR" : task.Waiting ? "ONAY BEKLİYOR" : "HAZIR";
        taskValue.TextColor=task==null && !lowering ? Theme.Muted : Theme.Safety;

        status.Text=task==null ? "Robot çağrı bekliyor" : Theme.Up(task.Name)+" · "+task.Point;
        status.TextColor=task==null ? Theme.Muted : Ink;
        detail.Text=task==null ? "İstediğiniz istasyonun ROBOTU ÇAĞIR düğmesine basın." : PhaseText(task);
        Steps(task);
        cancel.IsVisible=task!=null || (!demo && link!=null);
        cancel.IsEnabled=!connecting;

        history.Text=board.History.Count==0 ? "> Kayıt yok" : string.Join("\n",board.History.Take(12).Select(h=>"> "+h));
        StationMap();
    }

    string PhaseText(Transfer task) => task.Phase switch
    {
        Phase.Approach => busy ? "Robot istasyona gidiyor" : "İstasyona gidiş bekliyor",
        Phase.Raise => "Tabla yükseliyor",
        Phase.Lower => "Tabla iniyor",
        Phase.Leave => $"Ürün bırakıldı · robot {task.Exit} noktasına çekiliyor",
        Phase.WaitForLoad => "Operatör ürünü koysun · ardından ÜRÜN YÜKLENDİ düğmesine basın",
        _ => "Ürünü platforma bırakmak için ÜRÜNÜ BIRAK düğmesine basın"
    };

    // Görev adımları: geçilen yeşil, aktif sarı, sıradaki gri.
    void Steps(Transfer? task)
    {
        steps.Clear();
        steps.IsVisible=task!=null;
        if(task==null) return;
        var chain=task.Kind switch
        {
            StationKind.Pickup => new[]{ ("GİT",Phase.Approach), ("YÜKSELT",Phase.Raise) },
            StationKind.Process => new[]{ ("GİT",Phase.Approach), ("BIRAKMA ONAYI",Phase.WaitForDrop), ("İNDİR",Phase.Lower) },
            StationKind.Operator when task.Exit!=null => new[]{ ("GİT",Phase.Approach), ("İNDİR",Phase.Lower), ("ÇEKİL · "+task.Exit,Phase.Leave) },
            StationKind.Operator => new[]{ ("GİT",Phase.Approach), ("YÜKLEME ONAYI",Phase.WaitForLoad), ("YÜKSELT",Phase.Raise) },
            _ => new[]{ ("GİT",Phase.Approach), ("İNDİR",Phase.Lower) }
        };
        int current=Array.FindIndex(chain,c=>c.Item2==task.Phase);
        for(int i=0;i<chain.Length;i++)
        {
            if(i>0) steps.Add(new Label { Text="▶", TextColor=Theme.Off, VerticalOptions=LayoutOptions.Center });
            var done=i<current; var now=i==current;
            var label=new Label { Text=$"{i+1}  {chain[i].Item1}", FontFamily=Theme.Font, FontSize=13, FontAttributes=FontAttributes.Bold, CharacterSpacing=1,
                TextColor=now ? Theme.OnSafety : done ? Theme.Ok : Theme.Muted };
            steps.Add(new Border { Content=label, Padding=new Thickness(10,6), StrokeShape=Theme.Square, StrokeThickness=1,
                Stroke=now ? Theme.Safety : done ? Theme.Ok : Theme.Edge, BackgroundColor=now ? Theme.Safety : Theme.Field });
        }
    }

    // Bağlantı nereden giderse gitsin: bağlantıyı kapat, görevi sonlandır, temiz duruma dön.
    void Drop(string reason,bool stateUnknown=true)
    {
        Disconnect();
        battery=null;
        board.Reset(reason,stateUnknown);
        board.Log("Bağlantı kapandı · "+reason);
        Save();
    }
    void Disconnect()
    {
        heartbeat.Stop();
        link?.Dispose();
        link=null;
    }
    Task ChangeMode()
    {
        if(link!=null) Drop("Mod değişti");
        demo=!demo; board=LoadBoard();
        if(!demo) address.Text=Config.Host;
        return Task.CompletedTask;
    }
    async Task CheckConnection()
    {
        var current=link;
        if(current==null || checking || busy) return;
        checking=true;
        try
        {
            battery=await current.Battery() ?? throw new InvalidDataException("Robot durum bilgisi alınamadı.");
            Render();
        }
        catch(Exception) when(current!=link || busy) { }
        catch(Exception e)
        {
            Drop("Robot yanıt vermiyor · "+e.Message);
            Render();
        }
        finally { checking=false; }
    }
    async Task Connect()
    {
        if(demo || busy) return;
        if(link!=null){ await LowerThenDisconnect(); return; }
        var host=address.Text?.Trim()??"";
        if(Uri.CheckHostName(host)==UriHostNameType.Unknown || host.Length==0)
            throw new InvalidDataException("Geçerli bir robot IP adresi veya cihaz adı girin.");
        var cfg=Config with { Host=host };
        cfg.Validate();
        busy=connecting=true;
        Render();
        var probe=new DispatcherLink(host);
        try
        {
            battery=await probe.Battery() ?? throw new InvalidDataException("Batarya bilgisi alınamadı.");
            if(live.Host!=host) { Write(Data("barnkat1-stations.json"),cfg); live=cfg; }
            address.Text=host;
            board.Log($"Bağlantı kuruldu · {host} · batarya %{battery*100:0}");
            Save();
            link=probe;
            heartbeat.Start();
        }
        catch { probe.Dispose(); link=null; battery=null; throw; }
        finally { busy=connecting=false; }
    }
    // "Bağlantıyı kes" ile çıkışta tabla yukarıdaysa önce bulunduğu yerde indirilir, sonra bağlantı kapanır.
    async Task LowerThenDisconnect()
    {
        if(board.Lifted!=true || board.At is not string at || link==null)
        {
            Drop("Kullanıcı bağlantıyı kesti",stateUnknown:false);
            return;
        }
        busy=lowering=true;
        using var cts=new CancellationTokenSource();
        run=cts;
        board.Reset("Bağlantı kesiliyor",stateUnknown:false);
        board.Log("Bağlantı kesilmeden önce tabla indiriliyor · "+at); Save(); Render();
        try
        {
            await link.Run(Config,new Leg("Tablayı indir",at,Config.Lower),Guid.NewGuid().ToString("N"),cts.Token);
            board.Lifted=false; board.Log(at+" · Tabla indi");
            Drop("Kullanıcı bağlantıyı kesti",stateUnknown:false);
        }
        catch(Exception e)
        {
            Drop("Tabla indirilemedi · "+e.Message);
            throw new InvalidOperationException("Tabla indirilemedi, bağlantı yine de kesildi. Robotu sahada kontrol edin.\n"+e.Message);
        }
        finally { run=null; busy=lowering=false; }
    }
    async Task CancelTask()
    {
        run?.Cancel();
        if(!demo && link!=null)
        {
            try { await link.Cancel(); board.Log("Robota iptal komutu gönderildi"); }
            catch(Exception e) { board.Log("İptal komutu yanıtı · "+e.Message); }
        }
        // Hareket sürüyorsa RunActive görevi kendisi sonlandırır.
        if(!busy && board.Active!=null) board.Reset("Kullanıcı iptal etti",stateUnknown:false);
        Save();
    }
    async Task EditSettings()
    {
        var form=new VerticalStackLayout{Padding=24,Spacing=8};
        Entry Field(string title,string value){form.Add(Heading(title,14));var input=Theme.Input(new Entry{Text=value});form.Add(input);return input;}
        var host=Field("Robot IP / cihaz adı",live.Host);var pickup=Field("1. nokta · İlk ürün (varınca yükselir)",live.Pickup);
        var process=Field("2. nokta · İkinci işlem (onayla iner)",live.Process);var finished=Field("Biten ürün / dolu yer (varınca iner)",live.Finished);
        form.Add(Heading("Operatörler · her satıra İsim=Nokta (onayla yükselir) veya İsim=Nokta>ÇıkışNoktası (iner, ürünü bırakıp çekilir)",14));
        var ops=Theme.Input(new Editor{Text=live.Operators,HeightRequest=90});form.Add(ops);
        var lift=Field("Kaldırma · modelin onaylı işlem JSON'u",live.Lift);
        var lower=Field("İndirme · modelin onaylı işlem JSON'u",live.Lower);
        var save=new Button{Text="SAHA AYARLARINI KAYDET",BackgroundColor=Theme.Safety,TextColor=Theme.OnSafety,CornerRadius=2,FontFamily=Theme.Font,FontAttributes=FontAttributes.Bold,MinimumHeightRequest=50};
        var back=new Button{Text="KAPAT",BackgroundColor=Theme.Steel,TextColor=Theme.Text,BorderColor=Theme.Edge,BorderWidth=1,CornerRadius=2,FontFamily=Theme.Font,FontAttributes=FontAttributes.Bold,MinimumHeightRequest=50};
        form.Insert(0,Theme.Section("SAHA AYARLARI"));form.Add(save);form.Add(back);
        var page=new ContentPage{Title="Saha ayarları",BackgroundColor=Theme.Bg,Content=new ScrollView{Content=form}};
        save.Clicked+=async(_,_)=>{
            try{
                if(busy || board.Active!=null) throw new InvalidOperationException("Aktif görev sürerken istasyonlar değiştirilemez.");
                var cfg=new Settings(host.Text?.Trim()??"",pickup.Text?.Trim()??"",process.Text?.Trim()??"",finished.Text?.Trim()??"",ops.Text??"",lift.Text??"",lower.Text??"");
                cfg.Validate();Write(Data("barnkat1-stations.json"),cfg);
                live=cfg;address.Text=cfg.Host;
                if(link!=null) Drop("Saha ayarları değişti");
                await Navigation.PopModalAsync();Render();
            }catch(Exception e){await page.DisplayAlertAsync("Saha ayarları",e.Message,"Tamam");}
        };
        back.Clicked+=async(_,_)=>await Navigation.PopModalAsync();
        await Navigation.PushModalAsync(page);
    }
}
