using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Threading;
using Microsoft.Win32;

namespace Lumen
{
    public sealed class Entry
    {
        public string Name, Path;
        // The local executable supplies its icon. Always open the original path
        // so shortcut arguments and working directories keep working.
        public string Executable;
        public byte AppRank { get {
            if (Executable == null) return 0;
            return Path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? (byte)2 : (byte)1;
        } }
        public bool IsDirectory;
        public long Bytes;
        public DateTime Modified;
    }

    // Arrays and entries are never mutated after publication. Offsets count UTF-16 code units.
    public sealed class Snapshot
    {
        public Entry[] Items = new Entry[0];
        public char[] Names = new char[0];
        public uint[] Offsets = new uint[1];
        public byte[] Applications = new byte[0];
    }

    public sealed class Catalog : IDisposable
    {
        static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        static readonly HashSet<string> Exclude = new HashSet<string>(IgnoreCase) {
            "AppData", "node_modules", "__pycache__", "venv", "bower_components",
            "build", "dist", "target", "obj", "cache", "caches", "coverage",
            "$RECYCLE.BIN", "System Volume Information"
        };
        // Include recall-on-open and recall-on-data-access placeholders in the exclusions.
        const FileAttributes Skip = FileAttributes.Hidden | FileAttributes.System |
            FileAttributes.Offline | FileAttributes.ReparsePoint | (FileAttributes)0x00440000;
        readonly string[] roots;
        readonly HashSet<string> startup = new HashSet<string>(IgnoreCase);
        readonly Dictionary<string, Entry> files = new Dictionary<string, Entry>(IgnoreCase);
        readonly List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        readonly object gate = new object();
        readonly Stopwatch clock = Stopwatch.StartNew();
        HashSet<string> pending = new HashSet<string>(IgnoreCase);
        long firstChange, lastChange, nextProgress, nextPreview;
        bool started, rescan;
        volatile bool stopped;
        Action<Snapshot, bool> publish;
        Action<int> progress;

        static string Folder(Environment.SpecialFolder id)
        {
            return Environment.GetFolderPath(id, Environment.SpecialFolderOption.DoNotVerify);
        }

        static bool Expected(Exception e)
        {
            return e is IOException || e is UnauthorizedAccessException || e is SecurityException ||
                e is ArgumentException || e is NotSupportedException;
        }

        static string[] Normalize(IEnumerable<string> paths)
        {
            var result = new List<string>();
            foreach (var value in paths)
            {
                if (String.IsNullOrWhiteSpace(value)) continue;
                try
                {
                    string path = Path.GetFullPath(value);
                    if (path.StartsWith(@"\\", StringComparison.Ordinal)) continue;
                    string drive = Path.GetPathRoot(path);
                    if (new DriveInfo(drive).DriveType == DriveType.Network) continue;
                    if (path.Length > drive.Length) path = path.TrimEnd('\\');
                    if (result.Exists(p => Inside(path, p))) continue;
                    result.RemoveAll(p => Inside(p, path));
                    result.Add(path);
                }
                catch (Exception e) { if (!Expected(e)) throw; }
            }
            return result.ToArray();
        }

        static bool Inside(string path, string root)
        {
            return IgnoreCase.Equals(path, root) ||
                path.StartsWith(root.EndsWith("\\") ? root : root + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static string[] DefaultRoots()
        {
            string downloads = null;
            try
            {
                downloads = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
                    "{374DE290-123F-4565-9164-39C4925E467B}", null) as string;
            }
            catch (Exception e) { if (!Expected(e)) throw; }
            string home = Folder(Environment.SpecialFolder.UserProfile);
            if (String.IsNullOrWhiteSpace(downloads) && !String.IsNullOrEmpty(home))
                downloads = Path.Combine(home, "Downloads");
            return Normalize(new[] {
                Folder(Environment.SpecialFolder.Programs), Folder(Environment.SpecialFolder.CommonPrograms),
                Folder(Environment.SpecialFolder.DesktopDirectory), downloads,
                Folder(Environment.SpecialFolder.MyDocuments), Folder(Environment.SpecialFolder.MyPictures),
                Folder(Environment.SpecialFolder.MyMusic), Folder(Environment.SpecialFolder.MyVideos)
            });
        }

        public Catalog(string[] roots)
        {
            this.roots = Normalize(roots ?? DefaultRoots());
            startup.Add(Folder(Environment.SpecialFolder.Startup));
            startup.Add(Folder(Environment.SpecialFolder.CommonStartup));
        }

        // Callbacks run on this one worker. UI code should dispatch them to the window.
        public void Start(Action<Snapshot, bool> publish, Action<int> progress)
        {
            if (publish == null) throw new ArgumentNullException("publish");
            lock (gate)
            {
                if (stopped) throw new ObjectDisposedException("Catalog");
                if (started) throw new InvalidOperationException("Catalog already started");
                started = true;
                this.publish = publish;
                this.progress = progress;
                var worker = new Thread(Run) { IsBackground = true, Name = "Lumen index",
                    Priority = ThreadPriority.BelowNormal };
                worker.SetApartmentState(ApartmentState.STA);
                worker.Start();
            }
        }

        public void Dispose()
        {
            lock (gate) { stopped = true; Monitor.PulseAll(gate); }
        }

        void Watch(string root)
        {
            try
            {
                var w = new FileSystemWatcher(root) {
                    IncludeSubdirectories = true, InternalBufferSize = 32768,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName |
                        NotifyFilters.Size | NotifyFilters.LastWrite | NotifyFilters.Attributes
                };
                watchers.Add(w);
                w.Created += (s, e) => Enqueue(e.FullPath);
                w.Deleted += (s, e) => Enqueue(e.FullPath);
                w.Changed += (s, e) => Enqueue(e.FullPath);
                w.Renamed += (s, e) => { Enqueue(e.OldFullPath); Enqueue(e.FullPath); };
                w.Error += (s, e) => Enqueue(null);
                w.EnableRaisingEvents = true;
            }
            catch (Exception e)
            {
                if (!(e is System.ComponentModel.Win32Exception) && !Expected(e)) throw;
            }
        }

        void Enqueue(string path)
        {
            lock (gate)
            {
                if (stopped || rescan) return;
                if (pending.Count == 0) firstChange = clock.ElapsedMilliseconds;
                lastChange = clock.ElapsedMilliseconds;
                if (path == null || pending.Count >= 4096) rescan = true;
                else pending.Add(path);
                Monitor.Pulse(gate);
            }
        }

        // Coalesce bursts. Events during a scan belong to the next batch.
        HashSet<string> TakeBatch()
        {
            lock (gate)
            {
                while (!stopped)
                {
                    if (pending.Count == 0 && !rescan) { Monitor.Wait(gate); continue; }
                    long delay = Math.Min(lastChange + 550, firstChange + 3500) - clock.ElapsedMilliseconds;
                    if (delay > 0) { Monitor.Wait(gate, (int)delay); continue; }
                    var batch = rescan ? null : pending;
                    pending = new HashSet<string>(IgnoreCase);
                    rescan = false;
                    return batch;
                }
                return null;
            }
        }

        void Run()
        {
            try
            {
                bool initial = true;
                HashSet<string> batch = null;
                while (!stopped)
                {
                    bool changed = false;
                    if (batch == null)
                    {
                        foreach (var watcher in watchers) watcher.Dispose();
                        watchers.Clear();
                        files.Clear();
                        if (initial) publish(new Snapshot(), true);
                        var dirs = new Queue<DirectoryInfo>();
                        foreach (string root in roots)
                        {
                            try
                            {
                                var dir = new DirectoryInfo(root);
                                // Windows can redirect the known Desktop itself to a local sync folder.
                                // This exception is not inherited by files or child directories.
                                FileAttributes mask = IgnoreCase.Equals(root, Folder(Environment.SpecialFolder.DesktopDirectory))
                                    ? Skip & ~FileAttributes.ReparsePoint : Skip;
                                if (!dir.Exists || (dir.Attributes & mask) != 0 || startup.Contains(root)) continue;
                                Watch(root);
                                dirs.Enqueue(dir);
                            }
                            catch (Exception e) { if (!Expected(e)) throw; }
                        }
                        nextPreview = clock.ElapsedMilliseconds + 350;
                        Scan(dirs, initial);
                        initial = false;
                        changed = true;
                    }
                    else
                    {
                        foreach (string path in batch)
                        {
                            if (stopped) return;
                            changed |= Update(path);
                        }
                    }
                    if (changed && !stopped) Send(false);
                    batch = TakeBatch();
                }
            }
            finally { foreach (var watcher in watchers) watcher.Dispose(); }
        }

        bool Allowed(FileSystemInfo item)
        {
            return (item.Attributes & Skip) == 0 && !item.Name.StartsWith(".", StringComparison.Ordinal) &&
                (!(item is DirectoryInfo) || (!Exclude.Contains(item.Name) && !startup.Contains(item.FullName)));
        }

        static Entry Describe(FileSystemInfo item)
        {
            var file = item as FileInfo;
            string name = item.Name;
            bool link = file != null && name.Length > 4 && name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
            bool candidate = link || (file != null && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
            if (link)
                name = name.Substring(0, name.Length - 4);
            return new Entry { Name = name, Path = item.FullName, IsDirectory = file == null,
                Executable = candidate ? LocalApps.ExecutableFor(item.FullName) : null,
                Bytes = file == null ? 0 : file.Length, Modified = item.LastWriteTime };
        }

        void Scan(Queue<DirectoryInfo> dirs, bool preview)
        {
            while (dirs.Count > 0 && !stopped)
            {
                var dir = dirs.Dequeue();
                try
                {
                    foreach (var item in dir.EnumerateFileSystemInfos())
                    {
                        if (stopped) return;
                        if (!Allowed(item)) continue;
                        files[item.FullName] = Describe(item);
                        if (item is DirectoryInfo) dirs.Enqueue((DirectoryInfo)item);
                        if (!preview) continue;
                        long now = clock.ElapsedMilliseconds;
                        if (now >= nextProgress && progress != null)
                        {
                            progress(files.Count);
                            nextProgress = now + 200;
                        }
                        if (now >= nextPreview)
                        {
                            Send(true);
                            nextPreview = clock.ElapsedMilliseconds + 1500;
                        }
                    }
                }
                catch (Exception e) { if (!Expected(e)) throw; }
            }
        }

        bool Update(string path)
        {
            Entry old;
            files.TryGetValue(path, out old);
            FileSystemInfo item = null;
            try
            {
                string parent = Path.GetDirectoryName(path);
                if (!files.ContainsKey(parent) && !Array.Exists(roots, r => IgnoreCase.Equals(r, parent)))
                    return false;
                var attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.Directory) != 0) item = new DirectoryInfo(path);
                else item = new FileInfo(path);
                if (!Allowed(item)) item = null;
                if (item != null && (old == null || old.IsDirectory == (item is DirectoryInfo)))
                {
                    Entry fresh = Describe(item);
                    if (old != null && fresh.Bytes == old.Bytes && fresh.Modified == old.Modified &&
                        fresh.Path == old.Path && fresh.Executable == old.Executable) return false;
                    files[path] = fresh;
                    if (fresh.IsDirectory && (old == null || old.Path != path))
                    {
                        var q = new Queue<DirectoryInfo>();
                        q.Enqueue((DirectoryInfo)item);
                        Scan(q, false);
                    }
                    return true;
                }
            }
            catch (Exception e) { if (!Expected(e)) throw; item = null; }
            if (old == null) return false;
            files.Remove(path);
            if (old.IsDirectory)
            {
                string prefix = path + "\\";
                var removed = new List<string>();
                foreach (string key in files.Keys)
                    if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) removed.Add(key);
                foreach (string key in removed) files.Remove(key);
            }
            if (item != null) Update(path);
            return true;
        }

        void Send(bool scanning)
        {
            var items = new Entry[files.Count];
            files.Values.CopyTo(items, 0);
            var starts = new uint[items.Length + 1];
            var applications = new byte[items.Length];
            int total = 0;
            for (int i = 0; i < items.Length; i++)
            {
                string path = items[i].Path;
                applications[i] = items[i].AppRank;
                total += path.Length - path.LastIndexOf('\\') - 1;
                starts[i + 1] = (uint)total;
            }
            var names = new char[total];
            for (int i = 0; i < items.Length; i++)
            {
                if (stopped) return;
                string path = items[i].Path;
                int source = path.LastIndexOf('\\') + 1;
                for (int j = (int)starts[i]; j < (int)starts[i + 1]; j++)
                    names[j] = Char.ToLowerInvariant(path[source++]);
            }
            if (!stopped) publish(new Snapshot { Items = items, Names = names, Offsets = starts, Applications = applications }, scanning);
        }

        static FileStream OpenLocal(string path)
        {
            if ((File.GetAttributes(path) & (Skip | FileAttributes.Directory)) != 0) return null;
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
                FileOptions.SequentialScan);
        }

        static bool SameBytes(FileStream left, FileStream right, byte[] a, byte[] b, CancellationToken token)
        {
            if (left.Length != right.Length) return false;
            left.Position = 0;
            long remaining = left.Length;
            while (remaining > 0)
            {
                token.ThrowIfCancellationRequested();
                int count = (int)Math.Min(a.Length, remaining);
                if (left.Read(a, 0, count) != count || right.Read(b, 0, count) != count) return false;
                for (int i = 0; i < count; i++) if (a[i] != b[i]) return false;
                remaining -= count;
            }
            return true;
        }

        // Only the explicit duplicate action compares file contents byte by byte.
        public static Entry[] FindCopies(Snapshot data, Entry original, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (data == null || original == null || original.IsDirectory) return new Entry[0];
            var matches = new List<Entry>();
            try
            {
                using (var left = OpenLocal(original.Path))
                {
                    if (left == null) return new Entry[0];
                    long bytes = left.Length;
                    byte[] a = new byte[65536], b = new byte[65536];
                    foreach (Entry candidate in data.Items)
                    {
                        token.ThrowIfCancellationRequested();
                        if (candidate.IsDirectory || candidate.Bytes != bytes ||
                            IgnoreCase.Equals(candidate.Path, original.Path)) continue;
                        try
                        {
                            using (var right = OpenLocal(candidate.Path))
                                if (right != null && SameBytes(left, right, a, b, token)) matches.Add(candidate);
                        }
                        catch (Exception e) { if (!Expected(e)) throw; }
                    }
                }
            }
            catch (Exception e) { if (!Expected(e)) throw; }
            return matches.ToArray();
        }
    }
}
