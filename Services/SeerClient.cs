using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using SeerPaletPanel.Models;

namespace SeerPaletPanel.Services;

/// <summary>
/// Seer (RBK) robot protokolu TCP istemcisi.
/// Mesaj = 16 byte başlık + JSON gövde, sayılar BIG-ENDIAN.
/// Başlık: [0]=0x5A, [1]=0x01, [2-3]=seri no, [4-7]=gövde uzunluğu,
///         [8-9]=API numarası, [10-15]=rezerve
/// </summary>
public sealed class SeerClient : IDisposable
{
    private const int HeaderSize = 16;
    private const int MaxBodySize = 4 * 1024 * 1024; // bozuk başlığa karşı güvenlik sınırı
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(5);

    private readonly string _host;
    private readonly ConcurrentDictionary<int, PortChannel> _channels = new();
    private int _seq;

    public SeerClient(string host) => _host = host;

    /// <summary>Endpoint'e istek yollar, robotun JSON cevabını döndürür.</summary>
    public async Task<string> SendAsync(SeerEndpoint endpoint, string json = "",
                                        CancellationToken ct = default)
    {
        // Her port kendi kilidine sahip: durum okuması acil durdurmayı bekletmez.
        var channel = _channels.GetOrAdd(endpoint.Port, _ => new PortChannel());
        await channel.Lock.WaitAsync(ct);
        try
        {
            var stream = await channel.GetStreamAsync(_host, endpoint.Port, ct);
            byte[] body = Encoding.UTF8.GetBytes(json);

            byte[] head = new byte[HeaderSize];
            head[0] = 0x5A;
            head[1] = 0x01;
            ushort seq = (ushort)(Interlocked.Increment(ref _seq) & 0xFFFF);
            ushort api = (ushort)endpoint.ApiNo;

            BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(2), seq);
            BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(4), (uint)body.Length);
            BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(8), api);

            await stream.WriteAsync(head, ct);
            if (body.Length > 0) await stream.WriteAsync(body, ct);

            // Cevap en fazla 5 sn içinde gelmeli
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(ReplyTimeout);

            byte[] rh = new byte[HeaderSize];
            await stream.ReadExactlyAsync(rh, cts.Token);
            uint len = BinaryPrimitives.ReadUInt32BigEndian(rh.AsSpan(4));
            if (len > MaxBodySize) throw new SeerException($"Geçersiz cevap uzunluğu: {len}");

            byte[] rb = new byte[len];
            await stream.ReadExactlyAsync(rb, cts.Token);
            return Encoding.UTF8.GetString(rb);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Kullanıcı iptal etmedi, yani süre doldu
            channel.Reset();
            throw new TimeoutException($"{endpoint.Name}: robot yanıt vermedi ({_host}:{endpoint.Port}).");
        }
        catch
        {
            // Hata olursa bu porttaki bağlantıyı at, bir sonraki çağrıda yeniden bağlanır
            channel.Reset();
            throw;
        }
        finally { channel.Lock.Release(); }
    }

    public void Dispose()
    {
        foreach (var channel in _channels.Values) channel.Reset();
        _channels.Clear();
    }

    /// <summary>Tek bir porta ait bağlantı + kilit.</summary>
    private sealed class PortChannel
    {
        private TcpClient? _tcp;

        public SemaphoreSlim Lock { get; } = new(1, 1);

        public async Task<NetworkStream> GetStreamAsync(string host, int port, CancellationToken ct)
        {
            if (_tcp is { Connected: true }) return _tcp.GetStream();

            Reset();
            var tcp = new TcpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(ConnectTimeout); // 3 sn içinde bağlanamazsa hata ver (arayüz donmasın)
            try
            {
                await tcp.ConnectAsync(host, port, cts.Token);
            }
            catch
            {
                tcp.Dispose();
                throw;
            }

            _tcp = tcp;
            return tcp.GetStream();
        }

        public void Reset()
        {
            _tcp?.Dispose();
            _tcp = null;
        }
    }
}
