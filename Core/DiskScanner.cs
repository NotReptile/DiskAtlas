using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;

namespace DiskAtlas.Core;

public sealed record ScanProgress(long Files, long Directories, long Bytes, string CurrentPath, TimeSpan Elapsed);
public sealed record ScanResult(ScanNode Root, long Files, long Directories, long Errors, long SkippedLinks, TimeSpan Elapsed, bool Cancelled, IReadOnlyList<string> Issues);

public sealed class DiskScanner
{
    private readonly record struct Entry(string Name, long Bytes, FileAttributes Attributes);

    private sealed class DirectoryEntries(string path, EnumerationOptions options)
        : FileSystemEnumerator<Entry>(path, options)
    {
        protected override Entry TransformEntry(ref FileSystemEntry entry)
        {
            var attributes = entry.Attributes;
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                return new(string.Empty, 0, attributes);
            return new(entry.FileName.ToString(), (attributes & FileAttributes.Directory) == 0 ? entry.Length : 0, attributes);
        }
    }

    public ScanResult Scan(string path, IProgress<ScanProgress>? progress, CancellationToken cancellation)
    {
        path = Path.GetFullPath(path);
        if (!Directory.Exists(path))
            throw new DirectoryNotFoundException();

        int workers = StorageDevice.HasNoSeekPenalty(path) ? Math.Min(Environment.ProcessorCount, 4) : 1;
        return new ScanSession(new ScanNode(path, true), progress, cancellation).Run(workers);
    }

    private sealed class ScanSession
    {
        private static readonly EnumerationOptions Options = new()
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = false,
            AttributesToSkip = 0,
            BufferSize = 64 * 1024
        };

        private readonly ScanNode root;
        private readonly IProgress<ScanProgress>? progress;
        private readonly CancellationToken cancellation;
        private readonly object gate = new();
        private readonly Stack<ScanNode> pending = new();
        private readonly List<ScanNode> visited = [];
        private readonly List<string> issues = [];
        private readonly Stopwatch watch = Stopwatch.StartNew();
        private long files, bytes, errors, skipped;
        private long reportedFiles, reportedBytes;
        private long lastReport = -200;
        private int active;
        private bool stopped;
        private bool interrupted;

        public ScanSession(ScanNode root, IProgress<ScanProgress>? progress, CancellationToken cancellation)
        {
            this.root = root;
            this.progress = progress;
            this.cancellation = cancellation;
            pending.Push(root);
        }

        public ScanResult Run(int workers)
        {
            using var registration = cancellation.Register(Stop);
            if (workers == 1) Work();
            else
            {
                var tasks = new Task[workers];
                for (int i = 0; i < tasks.Length; i++)
                    tasks[i] = Task.Run(Work);
                Task.WhenAll(tasks).GetAwaiter().GetResult();
            }

            // Parents are always taken before their children. Aggregate only after workers stop writing.
            bool cancelled = interrupted || pending.Count != 0;
            if (cancelled)
            {
                root.Incomplete = true;
                foreach (var node in pending)
                {
                    node.Incomplete = true;
                    if (node.Parent is { } parent) parent.Incomplete = true;
                }
            }

            for (int i = visited.Count - 1; i >= 0; i--)
            {
                var node = visited[i];
                if (node.Parent is { } parent)
                {
                    parent.Bytes += node.Bytes;
                    parent.FileCount += node.FileCount;
                    parent.Incomplete |= node.Incomplete;
                }
            }

            watch.Stop();
            progress?.Report(new(files, visited.Count, bytes, root.Path, watch.Elapsed));
            return new(root, files, visited.Count, errors, skipped, watch.Elapsed, cancelled, issues);
        }

        private void Work()
        {
            try
            {
                var subdirectories = new List<ScanNode>();
                while (Take() is { } directory)
                {
                    ReadDirectory(directory, subdirectories);
                    subdirectories.Clear();
                }
            }
            catch
            {
                // Release waiting workers if a worker fails unexpectedly.
                Stop();
                throw;
            }
        }

        private ScanNode? Take()
        {
            lock (gate)
            {
                while (!stopped && pending.Count == 0 && active != 0)
                    Monitor.Wait(gate);
                if (stopped || !pending.TryPop(out var directory)) return null;
                active++;
                visited.Add(directory);
                return directory;
            }
        }

        private void ReadDirectory(ScanNode directory, List<ScanNode> subdirectories)
        {
            long links = 0;
            uint steps = 0;
            string? issue = null;
            bool cancelled = false;
            try
            {
                cancellation.ThrowIfCancellationRequested();
                using var entries = new DirectoryEntries(directory.Path, Options);
                while (entries.MoveNext())
                {
                    cancellation.ThrowIfCancellationRequested();
                    var entry = entries.Current;
                    // Do not cross junctions, mount points, symlinks or hydrate cloud placeholders.
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        links++;
                        directory.Incomplete = true;
                        continue;
                    }

                    var child = new ScanNode(entry.Name, directory, (entry.Attributes & FileAttributes.Directory) != 0);
                    directory.Children.Add(child);
                    if (child.IsDirectory) subdirectories.Add(child);
                    else
                    {
                        child.Bytes = entry.Bytes;
                        child.FileCount = 1;
                        directory.Bytes += entry.Bytes;
                        directory.FileCount++;
                    }

                    if ((steps++ & 127) == 0) Report(directory);
                }
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
            {
                directory.Incomplete = true;
                issue = $"{directory.Path}: {e.Message}";
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                directory.Incomplete = true;
                cancelled = true;
            }

            Report(directory);
            lock (gate)
            {
                files += directory.FileCount;
                bytes += directory.Bytes;
                skipped += links;
                interrupted |= cancelled;

                if (issue is not null)
                {
                    errors++;
                    if (issues.Count < 100) issues.Add(issue);
                }
                foreach (var childDirectory in subdirectories)
                    pending.Push(childDirectory);
                active--;
                if (subdirectories.Count != 0 || active == 0)
                    Monitor.PulseAll(gate);
            }
        }

        private void Report(ScanNode current)
        {
            if (progress is null) return;
            long previous = Volatile.Read(ref lastReport);
            long now = watch.ElapsedMilliseconds;
            if (now - previous < 150 || Interlocked.CompareExchange(ref lastReport, now, previous) != previous)
                return;

            ScanProgress update;
            lock (gate)
            {
                reportedFiles = Math.Max(reportedFiles, files + current.FileCount);
                reportedBytes = Math.Max(reportedBytes, bytes + current.Bytes);
                update = new(reportedFiles, visited.Count, reportedBytes, current.Path, watch.Elapsed);
            }
            progress.Report(update);
        }

        private void Stop()
        {
            lock (gate)
            {
                stopped = true;
                Monitor.PulseAll(gate);
            }
        }
    }
}
