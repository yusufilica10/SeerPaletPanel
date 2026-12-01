using Microsoft.Maui.Controls.Shapes;

namespace SeerPaletPanel;

// Endüstriyel HMI teması: koyu grafit zemin, emniyet sarısı vurgu, DIN tarzı yazı (Bahnschrift).
static class Theme
{
    public static readonly Color
        Bg = Color.FromArgb("#16191C"),
        Header = Color.FromArgb("#0D0F11"),
        Panel = Color.FromArgb("#22272B"),
        Edge = Color.FromArgb("#3A4249"),
        Field = Color.FromArgb("#0F1214"),
        Text = Color.FromArgb("#E8EAEC"),
        Muted = Color.FromArgb("#8D979F"),
        Safety = Color.FromArgb("#F5B800"),
        OnSafety = Color.FromArgb("#111111"),
        Steel = Color.FromArgb("#343B42"),
        Ok = Color.FromArgb("#2FBF4A"),
        Warn = Color.FromArgb("#F59E0B"),
        Fault = Color.FromArgb("#E5383B"),
        Danger = Color.FromArgb("#B3261E"),
        Console = Color.FromArgb("#0A0C0D"),
        LogText = Color.FromArgb("#9CCB94"),
        Off = Color.FromArgb("#4A5259");

    static readonly System.Globalization.CultureInfo Tr = new("tr-TR");
    public static string Up(string text) => text.ToUpper(Tr);

    public const string Font = "Bahnschrift", Mono = "Consolas";

    public static Shape Square => new RoundRectangle { CornerRadius = 2 };

    // Sarı-siyah ikaz şeridi.
    public static Brush Hazard()
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.15) };
        const int stripes = 80;
        for (int i = 0; i < stripes; i++)
        {
            var color = i % 2 == 0 ? Safety : OnSafety;
            brush.GradientStops.Add(new GradientStop(color, (float)i / stripes));
            brush.GradientStops.Add(new GradientStop(color, (float)(i + 1) / stripes));
        }
        return brush;
    }

    public static Label Section(string title) => new()
    {
        Text = title, FontFamily = Font, FontSize = 13, CharacterSpacing = 2,
        TextColor = Safety, FontAttributes = FontAttributes.Bold
    };

    public static T Input<T>(T input) where T : InputView
    {
        input.BackgroundColor = Field; input.TextColor = Text;
        input.PlaceholderColor = Muted; input.FontFamily = Mono;
        return input;
    }
}
