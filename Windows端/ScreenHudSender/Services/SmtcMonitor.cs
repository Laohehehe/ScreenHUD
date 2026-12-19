using System.Security.Cryptography;
using ScreenHudSender.Models;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace ScreenHudSender.Services;

/// <summary>SMTC 当前媒体会话：标题、艺术家、专辑、播放状态、进度与 64–512px 缩略封面（默认 128；按媒体缓存，artist 歌词变化不触发重编码）。</summary>
public sealed class SmtcMonitor
{
    private int _thumbnailMaxSize = 128;
    private readonly SemaphoreSlim _managerGate = new(1, 1);

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private string _lastThumbnailKey = "";
    private string? _lastThumbnailErrorKey;
    private ThumbnailInfo? _cachedThumbnail;

    /// <summary>发送封面最长边上限（64–512px，默认 128）。变更后下一次读取会用新尺寸重新编码。</summary>
    public int ThumbnailMaxSize
    {
        get => Volatile.Read(ref _thumbnailMaxSize);
        set => Volatile.Write(ref _thumbnailMaxSize, SettingsStore.NormalizeCoverClarity(value));
    }

    public async Task<SmtcInfo> ReadAsync(CancellationToken cancellationToken)
    {
        var info = new SmtcInfo();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var manager = await GetManagerAsync();
            var session = manager.GetCurrentSession();
            if (session is null)
            {
                _lastThumbnailKey = "";
                _cachedThumbnail = null;
                return info;
            }

            info.Available = true;
            info.SourceApp = session.SourceAppUserModelId;
            var media = await session.TryGetMediaPropertiesAsync();
            info.Title = media.Title ?? "";
            info.Artist = media.Artist ?? "";
            info.Album = media.AlbumTitle ?? "";

            var playback = session.GetPlaybackInfo();
            info.PlaybackStatus = playback.PlaybackStatus.ToString();

            var timeline = session.GetTimelineProperties();
            var duration = timeline.EndTime - timeline.StartTime;
            var position = timeline.Position;
            if (playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            {
                var rate = playback.PlaybackRate ?? 1.0;
                var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                if (elapsed > TimeSpan.Zero && elapsed < TimeSpan.FromHours(12) && rate > 0)
                {
                    position += TimeSpan.FromMilliseconds(elapsed.TotalMilliseconds * rate);
                }
            }
            var durationMs = Math.Max(0, duration.TotalMilliseconds);
            var positionMs = Math.Max(0, position.TotalMilliseconds);
            if (durationMs > 0)
            {
                positionMs = Math.Min(positionMs, durationMs);
            }
            info.DurationMs = Math.Round(durationMs);
            info.PositionMs = Math.Round(positionMs);

            info.Thumbnail = await ReadThumbnailAsync(media, info, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            info.Available = false;
            info.Error = ex.Message;
            _manager = null;
        }
        return info;
    }

    private async Task<GlobalSystemMediaTransportControlsSessionManager> GetManagerAsync()
    {
        var manager = _manager;
        if (manager is not null)
        {
            return manager;
        }
        await _managerGate.WaitAsync().ConfigureAwait(false);
        try
        {
            return _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        }
        finally
        {
            _managerGate.Release();
        }
    }

    /// <summary>执行安卓端回传的媒体控制命令：media.previous / media.playPause / media.next。</summary>
    public async Task<bool> ExecuteCommandAsync(string action)
    {
        var manager = await GetManagerAsync().ConfigureAwait(false);
        var session = manager.GetCurrentSession();
        if (session is null)
        {
            return false;
        }
        switch (action)
        {
            case "media.previous":
                return await session.TrySkipPreviousAsync();
            case "media.playPause":
                return await session.TryTogglePlayPauseAsync();
            case "media.next":
                return await session.TrySkipNextAsync();
            default:
                return false;
        }
    }

    private async Task<ThumbnailInfo?> ReadThumbnailAsync(
        GlobalSystemMediaTransportControlsSessionMediaProperties media,
        SmtcInfo info,
        CancellationToken cancellationToken)
    {
        // Artist 不参与缓存键：部分播放器（如 此处为敏感内容,已省略 的 SMTC 歌词）会把歌词实时写入 artist，
        // 每秒变化不应导致封面重读重编码。TrackNumber 用于区分同标题/同专辑的不同曲目。
        var maxSize = ThumbnailMaxSize;
        var key = $"{info.SourceApp}\u001f{info.Title}\u001f{info.Album}\u001f{media.TrackNumber}\u001f{maxSize}";
        var reference = media.Thumbnail;
        if (reference is null)
        {
            _lastThumbnailKey = key;
            _cachedThumbnail = null;
            return null;
        }
        if (key == _lastThumbnailKey && _cachedThumbnail is not null)
        {
            return _cachedThumbnail;
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var source = await reference.OpenReadAsync();
            var encoded = await EncodeThumbnailAsync(source, maxSize);
            if (encoded is null)
            {
                _lastThumbnailKey = key;
                _cachedThumbnail = null;
                return null;
            }
            var hash = Convert.ToHexString(SHA256.HashData(encoded.Bytes))[..16];
            var thumbnail = new ThumbnailInfo
            {
                Mime = "image/jpeg",
                Width = (int)encoded.Width,
                Height = (int)encoded.Height,
                Hash = hash,
                Base64 = Convert.ToBase64String(encoded.Bytes),
            };
            _lastThumbnailKey = key;
            _cachedThumbnail = thumbnail;
            _lastThumbnailErrorKey = null;
            return thumbnail;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (_lastThumbnailErrorKey != key)
            {
                _lastThumbnailErrorKey = key;
                AppLog.Warn("生成缩略封面失败: " + ex.Message);
            }
            _cachedThumbnail = null;
            _lastThumbnailKey = "";
            return null;
        }
    }

    private static async Task<EncodedThumbnail?> EncodeThumbnailAsync(IRandomAccessStream source, int maxSize)
    {
        var decoder = await BitmapDecoder.CreateAsync(source);
        var width = decoder.PixelWidth;
        var height = decoder.PixelHeight;
        if (width == 0 || height == 0)
        {
            return null;
        }
        var scale = Math.Min(1.0, maxSize / (double)Math.Max(width, height));
        var targetWidth = (uint)Math.Max(1, Math.Round(width * scale));
        var targetHeight = (uint)Math.Max(1, Math.Round(height * scale));

        using var bitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            new BitmapTransform
            {
                ScaledWidth = targetWidth,
                ScaledHeight = targetHeight,
                InterpolationMode = BitmapInterpolationMode.Fant,
            },
            ExifOrientationMode.IgnoreExifOrientation,
            ColorManagementMode.DoNotColorManage);

        using var output = new InMemoryRandomAccessStream();
        BitmapEncoder encoder;
        try
        {
            var options = new KeyValuePair<string, BitmapTypedValue>[]
            {
                new("ImageQuality", new BitmapTypedValue(0.85f, PropertyType.Single)),
            };
            encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, output, options);
        }
        catch
        {
            encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, output);
        }
        encoder.SetSoftwareBitmap(bitmap);
        await encoder.FlushAsync();

        if (output.Size == 0 || output.Size > int.MaxValue)
        {
            return null;
        }
        output.Seek(0);
        var bytes = new byte[(int)output.Size];
        using (var reader = new DataReader(output.GetInputStreamAt(0)))
        {
            await reader.LoadAsync((uint)bytes.Length);
            reader.ReadBytes(bytes);
        }
        return new EncodedThumbnail(bytes, targetWidth, targetHeight);
    }

    private sealed record EncodedThumbnail(byte[] Bytes, uint Width, uint Height);
}
