using Microsoft.UI.Xaml;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace SeerPaletPanel.WinUI
{
    /// <summary>
    /// Provides application-specific behavior to supplement the default Application class.
    /// </summary>
    public partial class App : MauiWinUIApplication
    {
        /// <summary>
        /// Initializes the singleton application object.  This is the first line of authored code
        /// executed, and as such is the logical equivalent of main() or WinMain().
        /// </summary>
        private static readonly System.Threading.Mutex InstanceLock = new(false, @"Local\SeerPaletPanel.SingleInstance");
        public App()
        {
            try { if (!InstanceLock.WaitOne(0)) Environment.Exit(0); }
            catch (System.Threading.AbandonedMutexException) { /* Previous instance exited before releasing the lock. */ }
            this.InitializeComponent();
        }

        protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
    }

}
