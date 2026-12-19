using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace ScreenHudSender.Services;

public enum ConnectionState
{
    Connecting,
    Connected,
    Reconnecting,
    Stopped,
}

/// <summary>
/// TCP 长连接发送器：负责连接、断线检测与自动重连；每帧以 UTF-8 字节（含换行）写入。
/// </summary>
public sealed class TelemetrySender
{
    private const int ConnectTimeoutMs = 5000;
    private const int ReconnectDelayMs = 1500;
    private const int SendTimeoutMs = 3000;

    private readonly string _host;
    private readonly int _port;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private Connection? _connection;
    private Task? _loopTask;
    private bool _started;

    public event Action<ConnectionState, string>? StateChanged;

    /// <summary>收到接收端回传的媒体控制命令（非 telemetry 行）。</summary>
    public event Action<string>? CommandReceived;

    public TelemetrySender(string host, int port)
    {
        _host = host;
        _port = port;
    }

    public void Start()
    {
        if (_started)
        {
            return;
        }
        _started = true;
        _loopTask = Task.Run(ConnectLoopAsync);
    }

    /// <summary>尝试写出一行 JSON；未连接时返回 false（该帧丢弃），写失败会断开并触发重连。</summary>
    public bool TrySend(byte[] line, out string? error)
    {
        Connection? connection;
        lock (_gate)
        {
            connection = _connection;
        }
        if (connection is null)
        {
            error = null;
            return false;
        }
        try
        {
            connection.Stream.Write(line, 0, line.Length);
            connection.Stream.Flush();
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            DropConnection(connection, ex.Message);
            return false;
        }
    }

    public async Task StopAsync()
    {
        try
        {
            _cts.Cancel();
        }
        catch
        {
            // ignore
        }
        Connection? connection;
        lock (_gate)
        {
            connection = _connection;
            _connection = null;
        }
        connection?.Completion.TrySetResult();
        connection?.Dispose();
        if (_loopTask is not null)
        {
            try
            {
                await _loopTask.ConfigureAwait(false);
            }
            catch
            {
                // 停止阶段忽略连接循环异常
            }
        }
    }

    public void Dispose()
    {
        try
        {
            _cts.Cancel();
        }
        catch
        {
            // ignore
        }
        Connection? connection;
        lock (_gate)
        {
            connection = _connection;
            _connection = null;
        }
        connection?.Completion.TrySetResult();
        connection?.Dispose();
    }

    private async Task ConnectLoopAsync()
    {
        var token = _cts.Token;
        var hadFailure = false;
        while (!token.IsCancellationRequested)
        {
            if (hadFailure)
            {
                StateChanged?.Invoke(ConnectionState.Reconnecting, $"正在重连 {_host}:{_port}…");
            }
            else
            {
                StateChanged?.Invoke(ConnectionState.Connecting, $"正在连接 {_host}:{_port}…");
            }

            TcpClient? client = null;
            try
            {
                client = new TcpClient();
                using (var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    timeoutCts.CancelAfter(ConnectTimeoutMs);
                    await client.ConnectAsync(_host, _port, timeoutCts.Token).ConfigureAwait(false);
                }
                client.NoDelay = true;
                client.SendTimeout = SendTimeoutMs;

                var connection = new Connection(client);
                lock (_gate)
                {
                    _connection = connection;
                }
                StateChanged?.Invoke(ConnectionState.Connected, $"已连接 {_host}:{_port}");
                AppLog.Info($"已连接接收端 {_host}:{_port}");

                using var readCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                var commandTask = ReadCommandsAsync(connection, readCts.Token);
                using (token.Register(() => connection.Completion.TrySetResult()))
                {
                    await connection.Completion.Task.ConfigureAwait(false);
                }
                readCts.Cancel();
                try
                {
                    await commandTask.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
                catch
                {
                    // 连接已被写失败路径关闭；外层统一重连。
                }

                lock (_gate)
                {
                    if (ReferenceEquals(_connection, connection))
                    {
                        _connection = null;
                    }
                }
                connection.Dispose();
                client = null;

                if (token.IsCancellationRequested)
                {
                    break;
                }
                hadFailure = true;
                StateChanged?.Invoke(ConnectionState.Reconnecting, $"连接已断开，正在重连 {_host}:{_port}…");
                try
                {
                    await Task.Delay(ReconnectDelayMs, token).ConfigureAwait(false);
                }
                catch
                {
                    break;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                client?.Dispose();
                break;
            }
            catch (Exception ex)
            {
                client?.Dispose();
                hadFailure = true;
                AppLog.Warn($"连接 {_host}:{_port} 失败: {ex.Message}");
                if (!token.IsCancellationRequested)
                {
                    StateChanged?.Invoke(ConnectionState.Reconnecting, $"连接失败：{ex.Message}（1.5 秒后重试）");
                    try
                    {
                        await Task.Delay(ReconnectDelayMs, token).ConfigureAwait(false);
                    }
                    catch
                    {
                        break;
                    }
                }
            }
        }
        StateChanged?.Invoke(ConnectionState.Stopped, "已停止");
    }

    private async Task ReadCommandsAsync(Connection connection, CancellationToken cancellationToken)
    {
        try
        {
            using var reader = new StreamReader(
                connection.Stream,
                new UTF8Encoding(false),
                detectEncodingFromByteOrderMarks: false,
                bufferSize: 4096,
                leaveOpen: true);
            while (!cancellationToken.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null)
                {
                    // 接收端关闭连接：唤醒连接主循环去重连。
                    if (connection.Completion.TrySetResult())
                    {
                        AppLog.Info("接收端关闭了连接");
                    }
                    break;
                }
                if (line.Length == 0)
                {
                    continue;
                }
                HandleCommandLine(line);
            }
        }
        catch (OperationCanceledException)
        {
            // 正常停止/连接切换
        }
        catch (Exception ex)
        {
            var signaled = connection.Completion.TrySetResult();
            if (signaled)
            {
                AppLog.Info("接收端关闭了连接或命令读取结束: " + ex.Message);
            }
        }
    }

    private void HandleCommandLine(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String ||
                type.GetString() != "command" ||
                !root.TryGetProperty("action", out var actionElement) || actionElement.ValueKind != JsonValueKind.String)
            {
                return;
            }
            var action = actionElement.GetString();
            if (action is not ("media.previous" or "media.playPause" or "media.next"))
            {
                return;
            }
            try
            {
                CommandReceived?.Invoke(action);
            }
            catch (Exception ex)
            {
                AppLog.Warn("处理媒体控制命令失败: " + ex.Message);
            }
        }
        catch (JsonException)
        {
            // 非命令/损坏行忽略
        }
    }

    private void DropConnection(Connection connection, string reason)
    {
        lock (_gate)
        {
            if (ReferenceEquals(_connection, connection))
            {
                _connection = null;
            }
        }
        connection.Completion.TrySetResult();
        connection.Dispose();
        AppLog.Warn("发送失败，连接断开: " + reason);
    }

    private sealed class Connection : IDisposable
    {
        private int _disposed;

        public Connection(TcpClient client)
        {
            Client = client;
            Stream = client.GetStream();
        }

        public TcpClient Client { get; }
        public NetworkStream Stream { get; }
        public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }
            try
            {
                Stream.Dispose();
            }
            catch
            {
                // ignore
            }
            try
            {
                Client.Dispose();
            }
            catch
            {
                // ignore
            }
        }
    }
}
