namespace SeerPaletPanel;

public sealed partial class PanelPage
{
    int StationColumns => Width > 0 && Width < 620 ? 1 : Width >= 950 ? 3 : 2;

    // Bu istasyonlar sıralı değildir: her biri ayrı, elle yapılan bir çağrıdır.
    IEnumerable<(StationKind Kind,string Name,string Point,string? Exit,string Role,string Color)> StationList()
    {
        yield return (StationKind.Pickup,"İlk ürün",Config.Pickup,null,"Varınca tabla yükselir · yüklü kalır","#D9730D");
        yield return (StationKind.Process,"İkinci işlem",Config.Process,null,"Varınca bekler · onayla tabla iner","#D9730D");
        foreach(var (name,(point,exit)) in Config.Stations())
            yield return (StationKind.Operator,name,point,exit,
                exit==null ? "Ürün konur · onayla tabla yükselir" : $"Varınca tabla iner · ürünü bırakıp {exit} noktasına çekilir","#C62828");
        yield return (StationKind.Finished,"Biten ürün",Config.Finished,null,"Varınca tabla iner","#4F6B82");
    }

    void StationMap()
    {
        stations.Clear(); stations.RowDefinitions.Clear(); stations.ColumnDefinitions.Clear();
        var columns = StationColumns;
        for (int i=0; i<columns; i++) stations.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        int index=0;
        foreach(var s in StationList())
        {
            int row=index/columns;
            if(stations.RowDefinitions.Count<=row) stations.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            stations.Add(Tile(index+1,s.Kind,s.Name,s.Point,s.Exit,s.Role,Color.FromArgb(s.Color)),index%columns,row);
            index++;
        }
    }

    View Tile(int number,StationKind kind,string name,string point,string? exit,string role,Color color)
    {
        var task=board.Active;
        bool current=task?.Point==point && task.Kind==kind;
        bool here=task==null && board.At==point;
        var (state,stateColor)=current ? (PhaseText(task!),Theme.Safety) :
            !Connected ? ("Bağlantı yok",Theme.Fault) :
            busy ? ("Robot başka görevde",Theme.Off) :
            here ? ("Robot burada · hazır",Theme.Ok) : ("Çağrıya hazır",Theme.Ok);

        var call=new Button();
        ButtonAction(call,"ROBOTU ÇAĞIR",async ()=>{
            if(!CanCall) return;
            Config.Validate();
            if(board.Active!=null) board.Reset("Yeni çağrı · "+point,stateUnknown:false);
            if(!board.Start(kind,name,point,exit)) return;
            Save();
            await RunActive();
        },true);
        call.BackgroundColor=call.BorderColor=color; call.TextColor=Colors.White;
        call.IsEnabled=CanCall && !current;

        var body=new VerticalStackLayout { Spacing=8 };
        var top=new Grid { ColumnDefinitions={ new(GridLength.Star), new(GridLength.Auto) } };
        var tag=new Label { Text=$"ST-{number:00}  ·  {point}"+(exit!=null ? $" → {exit}" : ""),FontFamily=Theme.Mono, FontSize=13, TextColor=Theme.Muted };
        var lamp=Lamp(12); lamp.Color=stateColor;
        top.Add(tag,0,0); top.Add(lamp,1,0);
        body.Add(top);
        body.Add(Heading(Theme.Up(name),20));
        body.Add(new Label { Text=role, FontFamily=Theme.Font, FontSize=13, TextColor=Theme.Muted });
        var stateLabel=Heading((current ? "▶ " : "")+state,15); stateLabel.TextColor=stateColor;
        body.Add(stateLabel);
        body.Add(call);

        // 2. nokta ve operatörler: varışta elle onay.
        if(kind is StationKind.Process || (kind is StationKind.Operator && exit==null))
        {
            var confirm=new Button();
            ButtonAction(confirm,kind==StationKind.Process ? "ÜRÜNÜ BIRAK · TABLAYI İNDİR" : "ÜRÜN YÜKLENDİ · TABLAYI YÜKSELT",async ()=>{
                if(!Connected || busy || !board.Confirm(point)) return;
                Save();
                await RunActive();
            },current && task!.Waiting);
            confirm.IsEnabled=Connected && !busy && current && task!.Waiting;
            body.Add(confirm);
        }
        foreach(var b in body.Children.OfType<Button>()) { b.MinimumHeightRequest=56; b.FontSize=16; }

        // Sol kenarda istasyon rengi; aktif istasyon sarı çerçeveli.
        var frame=new Grid { ColumnDefinitions={ new(new GridLength(8)), new(GridLength.Star) } };
        frame.Add(new BoxView { Color=color },0,0);
        frame.Add(new ContentView { Content=body, Padding=new Thickness(14,12) },1,0);
        return new Border { Content=frame, BackgroundColor=Theme.Panel, StrokeShape=Theme.Square,
            Stroke=current ? Theme.Safety : Theme.Edge, StrokeThickness=current ? 2 : 1 };
    }

    protected override void OnSizeAllocated(double width,double height)
    {
        base.OnSizeAllocated(width,height);
        if(board!=null && stations.ColumnDefinitions.Count!=StationColumns) StationMap();
    }

    // Etkin görevin komutlarını sırayla yürütür; onay bekleyen aşamada durur.
    // Hata, iptal veya bağlantı kopmasında görev yarıda bırakılır, kaldığı yerden devam edilmez.
    async Task RunActive()
    {
        if(!Connected || busy || board.Active is null or { Waiting: true }) return;
        busy=true;
        using var cts=new CancellationTokenSource();
        run=cts;
        try
        {
            while(board.Active is { Waiting: false } task)
            {
                var leg=task.Next(Config);
                board.Log(leg.Title+" · "+leg.Point); Save(); Render();
                if(demo) await Task.Delay(900,cts.Token);
                else await link!.Run(Config,leg,Guid.NewGuid().ToString("N"),cts.Token);
                board.CompleteLeg(); Save(); Render();
            }
        }
        catch(OperationCanceledException) when(cts.IsCancellationRequested)
        {
            board.Reset("Kullanıcı iptal etti"); Save();
        }
        catch(Exception ex)
        {
            // Robotun bildirdiği hata bağlantıyı koparmaz; ağ hataları bağlantıyı kapatır.
            if(!demo && ex is not (InvalidOperationException or InvalidDataException)) Drop(ex.Message);
            else { board.Reset(ex.Message); Save(); }
            throw;
        }
        finally { run=null; busy=false; Render(); }
    }
}
