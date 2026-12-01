namespace SeerPaletPanel.Services;

/// <summary>Robot hata kodu döndürdüğünde veya protokol bozulduğunda fırlatılır.</summary>
public sealed class SeerException : Exception
{
    public SeerException(string message) : base(message) { }
}
