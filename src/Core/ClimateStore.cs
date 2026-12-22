using System.IO.Compression;
using System.Text.Json;

namespace Oblivious.Core;

// Keep the existing normal-{grid}-{zone}.gz contract. These files are optional, so
// a damaged entry must never affect the forecast or erase the previous good copy.
internal static class ClimateStore
{
    private const int Samples = 10958;
    private const int MaxCompressedBytes = 3_000_000;
    private const int MaxExpandedBytes = 12 * 1024 * 1024;

    internal static string FileName(string storage, City city, string zone) =>
        Path.Combine(storage, "Cache", "Weather34", "normal-" + DailyBook.Grid(city) + "-" +
            string.Concat(zone.Where(char.IsAsciiLetterOrDigit)) + ".gz");

    internal static bool Complete(IReadOnlyCollection<Daily> rows)
    {
        if (rows.Count != Samples) return false;
        var unique = new HashSet<DateOnly>(Samples);
        foreach (var row in rows)
            if (row is null || row.date.Year is < 1991 or > 2020 || row.source != Basis.History ||
                !double.IsFinite(row.hi) || !double.IsFinite(row.lo) || row.hi < row.lo || !unique.Add(row.date))
                return false;
        return true;
    }

    // Decoding and climatology aggregation run on the same worker, on a private book.
    internal static bool ReadInto(string path, DailyBook target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length is <= 0 or > MaxCompressedBytes) return false;
            using var file = info.OpenRead();
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            using var decoded = new MemoryStream();
            var buffer = new byte[32768];
            int n;
            while ((n = gzip.Read(buffer)) > 0)
            {
                token.ThrowIfCancellationRequested();
                if (decoded.Length + n > MaxExpandedBytes) return false;
                decoded.Write(buffer, 0, n);
            }
            var rows = JsonSerializer.Deserialize<Daily[]>(decoded.GetBuffer().AsSpan(0, (int)decoded.Length));
            if (rows == null || !Complete(rows)) return false;
            token.ThrowIfCancellationRequested();
            target.Merge(rows);
            target.Climate();
            return target.HasClimate;
        }
        catch (Exception ex) when (Feeds.Recoverable(ex) && !token.IsCancellationRequested) { return false; }
    }

    internal static async Task<bool> SaveAsync(string path, IReadOnlyCollection<Daily> rows, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Complete(rows)) return false;
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
            await using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
                await JsonSerializer.SerializeAsync(gzip, rows, cancellationToken: token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (new FileInfo(temp).Length > MaxCompressedBytes) return false;
            File.Move(temp, path, true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        finally
        {
            try { File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
