using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;

namespace Lumen
{
    internal static class LocalApps
    {
        const FileAttributes Skip = FileAttributes.Offline | FileAttributes.ReparsePoint |
            (FileAttributes)0x00440000; // Recall on open or data access.
        static readonly Guid ShellLink = new Guid("00021401-0000-0000-C000-000000000046");

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint QueryDosDeviceW(string device, StringBuilder target, int length);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint GetFullPathNameW(string path, int length, StringBuilder result, IntPtr part);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern uint GetLongPathNameW(string path, StringBuilder result, int length);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern FileAttributes GetFileAttributesW(string path);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool GetBinaryTypeW(string path, out uint type);

        internal static string ExecutableFor(string path)
        {
            try
            {
                if (String.IsNullOrEmpty(path)) return null;
                if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    path = LocalFile(path);
                    if (path == null) return null;
                    path = LinkTarget(path);
                }
                if (path == null || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return null;
                path = LocalFile(path);
                uint type;
                return path != null && GetBinaryTypeW(path, out type) && (type == 0 || type == 6)
                    ? path : null;
            }
            catch (Exception e)
            {
                if (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException ||
                    e is SecurityException || e is ArgumentException || e is NotSupportedException) return null;
                throw;
            }
        }

        static string LocalFile(string path)
        {
            if (path.Length < 4 || path.Length >= 32768 || path[1] != ':' ||
                (path[2] != '\\' && path[2] != '/') || path.IndexOf(':', 2) >= 0 ||
                path.IndexOf('\0') >= 0) return null;
            char drive = Char.ToUpperInvariant(path[0]);
            if (drive < 'A' || drive > 'Z') return null;

            // Reject mapped drives and aliases before probing paths or expanding short names.
            var buffer = new StringBuilder(Math.Max(512, path.Length + 1));
            if (QueryDosDeviceW(path.Substring(0, 2), buffer, buffer.Capacity) == 0 ||
                !buffer.ToString().StartsWith(@"\Device\HarddiskVolume", StringComparison.OrdinalIgnoreCase))
                return null;
            uint size = GetFullPathNameW(path, buffer.Capacity, buffer, IntPtr.Zero);
            if (size == 0 || size >= buffer.Capacity) return null;
            path = buffer.ToString();

            // Check ancestors first. A local-looking path can cross a junction to a remote share.
            for (int i = 3; (i = path.IndexOf('\\', i)) >= 0; i++)
                if ((GetFileAttributesW(path.Substring(0, i)) & Skip) != 0) return null;
            if ((GetFileAttributesW(path) & (Skip | FileAttributes.Hidden | FileAttributes.System |
                FileAttributes.Directory)) != 0) return null;
            if (path.IndexOf('~') < 0) return path;
            size = GetLongPathNameW(path, buffer, buffer.Capacity);
            if (size == 0 || size >= buffer.Capacity) return null;
            string expanded = buffer.ToString();
            return expanded.EndsWith(path.Substring(path.Length - 4), StringComparison.OrdinalIgnoreCase)
                ? expanded : null;
        }

        // Read only MS-SHLLINK's local LinkInfo and environment target. Never bind a shell
        // item, follow a PIDL, resolve a missing link, or consult a network location.
        static string LinkTarget(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(stream))
            {
                if (stream.Length < 80 || stream.Length > 1024 * 1024 || reader.ReadInt32() != 76 ||
                    new Guid(reader.ReadBytes(16)) != ShellLink) return null;
                int flags = reader.ReadInt32();
                if ((flags & 0x1000) != 0) return null; // Installer (Darwin) link.
                stream.Position = 76;
                if ((flags & 1) != 0) stream.Seek(reader.ReadUInt16(), SeekOrigin.Current);
                string target = null;
                if ((flags & 2) != 0)
                {
                    int length = reader.ReadInt32();
                    if (length < 28 || length - 4 > stream.Length - stream.Position) return null;
                    stream.Seek(-4, SeekOrigin.Current);
                    byte[] data = reader.ReadBytes(length);
                    if (data.Length != length) return null;
                    int header = BitConverter.ToInt32(data, 4);
                    if ((header != 28 && header < 36) || header > length || BitConverter.ToInt32(data, 8) != 1)
                        return null; // Only VolumeIDAndLocalBasePath, never CommonNetworkRelativeLink.
                    bool wide = header >= 36;
                    int volume = BitConverter.ToInt32(data, 12);
                    int start = BitConverter.ToInt32(data, wide ? 28 : 16);
                    int suffix = BitConverter.ToInt32(data, wide ? 32 : 24);
                    if (volume < header || volume > length - 16 || start < header || suffix < header)
                        return null;
                    // Ignore stale LinkInfo for ForceNoLinkInfo or environment-based links.
                    if ((flags & 0x02000300) == 0)
                        target = Terminated(data, start, wide) + Terminated(data, suffix, wide);
                }
                // StringData consists of up to five counted strings in flag order.
                int width = (flags & 0x80) != 0 ? 2 : 1;
                for (int bit = 4; bit <= 64; bit <<= 1)
                    if ((flags & bit) != 0) stream.Seek(reader.ReadUInt16() * width, SeekOrigin.Current);
                while (true)
                {
                    int length = reader.ReadInt32();
                    if (length == 0) break;
                    if (length < 8 || length - 4 > stream.Length - stream.Position) return null;
                    int signature = reader.ReadInt32();
                    if (signature == unchecked((int)0xA0000001) && (flags & 0x200) != 0)
                    {
                        if (length != 788) return null;
                        byte[] data = reader.ReadBytes(780);
                        string raw = Terminated(data, 260, true);
                        if (raw.Length == 0) raw = Terminated(data, 0, false);
                        target = Environment.ExpandEnvironmentVariables(raw);
                    }
                    else stream.Seek(length - 8, SeekOrigin.Current);
                }
                return target;
            }
        }

        static string Terminated(byte[] data, int start, bool wide)
        {
            int width = wide ? 2 : 1;
            for (int i = start; i <= data.Length - width; i += width)
                if (data[i] == 0 && (!wide || data[i + 1] == 0))
                    return (wide ? Encoding.Unicode : Encoding.Default).GetString(data, start, i - start);
            throw new InvalidDataException();
        }
    }
}
