using System.Threading;

public class SyncResult
{
    private int _downloadedCount;
    private int _overwriteCount;
    private int _skippedCount;
    private int _errorCount;

    public int DownloadedCount => Volatile.Read(ref _downloadedCount);
    public int OverwriteCount => Volatile.Read(ref _overwriteCount);
    public int SkippedCount => Volatile.Read(ref _skippedCount);
    public int ErrorCount => Volatile.Read(ref _errorCount);

    public void IncrementDownloaded() => Interlocked.Increment(ref _downloadedCount);
    public void IncrementOverwrite() => Interlocked.Increment(ref _overwriteCount);
    public void IncrementSkipped() => Interlocked.Increment(ref _skippedCount);
    public void IncrementError() => Interlocked.Increment(ref _errorCount);
}
