namespace SeerPaletPanel;
public static class MauiProgram
{
    public static MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiApp<App>().Build();
}
public sealed class App : Application
{
    // Endüstriyel koyu tema: yerel denetimler (giriş kutuları, diyaloglar) da koyu çizilsin.
    public App() => UserAppTheme = AppTheme.Dark;
    protected override Window CreateWindow(IActivationState? state) =>
        new(new PanelPage()) { Title = "SEER | Palet taşıma", Width = 1080, Height = 830 };
}