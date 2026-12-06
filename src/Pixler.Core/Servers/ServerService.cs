using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Pixler.Core.Services;

namespace Pixler.Core.Servers;

public sealed class ServerEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New server";
    public string Address { get; set; } = "";
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
}

public interface IServerStore
{
    Task<IReadOnlyList<ServerEntry>> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(IReadOnlyList<ServerEntry> servers, CancellationToken cancellationToken = default);
}

public sealed class ServerStore : IServerStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IAppPaths _paths;

    public ServerStore(IAppPaths paths)
    {
        _paths = paths;
    }

    private string PathFile => Path.Combine(_paths.DataRoot, "servers.json");

    public async Task<IReadOnlyList<ServerEntry>> LoadAsync(CancellationToken cancellationToken = default)
    {
        _paths.EnsureCreated();
        if (!File.Exists(PathFile))
        {
            return [];
        }

        await using var stream = File.OpenRead(PathFile);
        return await JsonSerializer.DeserializeAsync<List<ServerEntry>>(stream, JsonOptions, cancellationToken).ConfigureAwait(false) ?? [];
    }

    public async Task SaveAsync(IReadOnlyList<ServerEntry> servers, CancellationToken cancellationToken = default)
    {
        _paths.EnsureCreated();
        var temp = PathFile + ".tmp";
        await using (var stream = File.Create(temp))
        {
            await JsonSerializer.SerializeAsync(stream, servers, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        File.Move(temp, PathFile, overwrite: true);
    }
}

public sealed record ServerStatus(
    bool Online,
    string? VersionName,
    int PlayersOnline,
    int PlayersMax,
    string Motd,
    int LatencyMs,
    string? FaviconDataUri,
    string? Error);

public interface IServerPingService
{
    Task<ServerStatus> PingAsync(string address, CancellationToken cancellationToken = default);
}

public sealed class ServerPingService : IServerPingService
{
    private const int ProtocolVersion = 769;

    public async Task<ServerStatus> PingAsync(string address, CancellationToken cancellationToken = default)
    {
        var (host, port) = ParseAddress(address);
        var started = System.Diagnostics.Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);
            await using var stream = client.GetStream();

            await WritePacketAsync(stream, BuildHandshake(host, port), timeout.Token).ConfigureAwait(false);
            await WritePacketAsync(stream, [0x00], timeout.Token).ConfigureAwait(false);

            var length = await ReadVarIntAsync(stream, timeout.Token).ConfigureAwait(false);
            if (length <= 0 || length > 4 * 1024 * 1024)
            {
                return Offline(started, "The server returned an invalid response.");
            }

            var payload = new byte[length];
            await stream.ReadExactlyAsync(payload, timeout.Token).ConfigureAwait(false);
            using var packet = new MemoryStream(payload);
            var packetId = await ReadVarIntAsync(packet, timeout.Token).ConfigureAwait(false);
            if (packetId != 0)
            {
                return Offline(started, "The server returned an unexpected packet.");
            }

            var json = await ReadStringAsync(packet, timeout.Token).ConfigureAwait(false);
            started.Stop();
            return ParseStatus(json, (int)started.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Offline(started, "The server did not respond in time.");
        }
        catch (Exception ex) when (ex is SocketException or IOException or JsonException)
        {
            return Offline(started, ex.Message);
        }
    }

    private static ServerStatus Offline(System.Diagnostics.Stopwatch watch, string error)
    {
        watch.Stop();
        return new ServerStatus(false, null, 0, 0, "", (int)watch.ElapsedMilliseconds, null, error);
    }

    private static ServerStatus ParseStatus(string json, int latency)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        var version = root.TryGetProperty("version", out var versionElement) &&
                      versionElement.TryGetProperty("name", out var versionName)
            ? versionName.GetString()
            : null;

        var online = 0;
        var max = 0;
        if (root.TryGetProperty("players", out var players))
        {
            if (players.TryGetProperty("online", out var onlineElement))
            {
                online = onlineElement.GetInt32();
            }

            if (players.TryGetProperty("max", out var maxElement))
            {
                max = maxElement.GetInt32();
            }
        }

        var motd = root.TryGetProperty("description", out var description)
            ? FlattenDescription(description)
            : string.Empty;

        var favicon = root.TryGetProperty("favicon", out var faviconElement) ? faviconElement.GetString() : null;
        return new ServerStatus(true, version, online, max, motd, latency, favicon, null);
    }

    private static string FlattenDescription(JsonElement description)
    {
        if (description.ValueKind == JsonValueKind.String)
        {
            return description.GetString() ?? string.Empty;
        }

        var builder = new StringBuilder();
        if (description.TryGetProperty("text", out var text))
        {
            builder.Append(text.GetString());
        }

        if (description.TryGetProperty("extra", out var extra) && extra.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in extra.EnumerateArray())
            {
                builder.Append(FlattenDescription(part));
            }
        }

        return builder.ToString();
    }

    private static byte[] BuildHandshake(string host, int port)
    {
        using var stream = new MemoryStream();
        WriteVarInt(stream, 0x00);
        WriteVarInt(stream, ProtocolVersion);
        WriteString(stream, host);
        stream.WriteByte((byte)(port >> 8));
        stream.WriteByte((byte)(port & 0xFF));
        WriteVarInt(stream, 1);
        return stream.ToArray();
    }

    private static async Task WritePacketAsync(Stream stream, byte[] payload, CancellationToken cancellationToken)
    {
        using var packet = new MemoryStream();
        WriteVarInt(packet, payload.Length);
        packet.Write(payload);
        packet.Position = 0;
        await packet.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void WriteVarInt(Stream stream, int value)
    {
        unchecked
        {
            var unsigned = (uint)value;
            do
            {
                var current = (byte)(unsigned & 0x7F);
                unsigned >>= 7;
                if (unsigned != 0)
                {
                    current |= 0x80;
                }

                stream.WriteByte(current);
            }
            while (unsigned != 0);
        }
    }

    private static async Task<int> ReadVarIntAsync(Stream stream, CancellationToken cancellationToken)
    {
        var result = 0;
        for (var shift = 0; shift < 35; shift += 7)
        {
            var buffer = new byte[1];
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                throw new IOException("The server closed the connection.");
            }

            var value = buffer[0];
            result |= (value & 0x7F) << shift;
            if ((value & 0x80) == 0)
            {
                return result;
            }
        }

        throw new IOException("The server sent an invalid packet length.");
    }

    private static void WriteString(Stream stream, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        WriteVarInt(stream, bytes.Length);
        stream.Write(bytes);
    }

    private static async Task<string> ReadStringAsync(Stream stream, CancellationToken cancellationToken)
    {
        var length = await ReadVarIntAsync(stream, cancellationToken).ConfigureAwait(false);
        if (length < 0 || length > 4 * 1024 * 1024)
        {
            throw new IOException("The server sent an invalid string length.");
        }

        var bytes = new byte[length];
        await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(bytes);
    }

    public static (string Host, int Port) ParseAddress(string address)
    {
        var value = (address ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return ("", 25565);
        }

        if (value.StartsWith('['))
        {
            var close = value.IndexOf(']');
            if (close > 0)
            {
                var host = value[1..close];
                var rest = value[(close + 1)..];
                if (rest.StartsWith(':') && int.TryParse(rest[1..], out var bracketPort))
                {
                    return (host, bracketPort);
                }

                return (host, 25565);
            }
        }

        var colon = value.LastIndexOf(':');
        if (colon > 0 && value.Count(c => c == ':') == 1 && int.TryParse(value[(colon + 1)..], out var port))
        {
            return (value[..colon], port);
        }

        return (value, 25565);
    }
}
