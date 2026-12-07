using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace NakamaFarsi.Sdk.Media
{
    public sealed class MediaStoredFile
    {
        public MediaStoredFile(string name, long length, DateTime lastWriteUtc)
        {
            Name = name;
            Length = length;
            LastWriteUtc = lastWriteUtc;
        }

        public string Name { get; }

        public long Length { get; }

        public DateTime LastWriteUtc { get; }
    }

    public interface IMediaStorage
    {
        string ReadText(string key);

        void WriteText(string key, string text);

        void DeleteText(string key);

        IEnumerable<string> TextKeys();

        bool Exists(string name);

        long Length(string name);

        string FullPath(string name);

        Stream Create(string name);

        Stream Open(string name);

        void Move(string from, string to);

        void Delete(string name);

        IEnumerable<MediaStoredFile> Files();
    }

    public interface IMediaDownloader
    {
        Task DownloadAsync(string url, Stream target, int timeoutSeconds, CancellationToken ct);
    }

    public sealed class FileMediaStorage : IMediaStorage
    {
        private const string MetaFolder = "meta";

        public FileMediaStorage(string root)
        {
            if (string.IsNullOrEmpty(root))
            {
                throw new ArgumentNullException(nameof(root));
            }

            Root = root;
        }

        public string Root { get; }

        private string MetaPath(string key) => Path.Combine(Root, MetaFolder, key + ".json");

        public string ReadText(string key)
        {
            var path = MetaPath(key);
            try
            {
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        public void WriteText(string key, string text)
        {
            var path = MetaPath(key);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, text ?? string.Empty);
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            File.Move(tmp, path);
        }

        public void DeleteText(string key)
        {
            var path = MetaPath(key);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        public IEnumerable<string> TextKeys()
        {
            var dir = Path.Combine(Root, MetaFolder);
            if (!Directory.Exists(dir))
            {
                return Enumerable.Empty<string>();
            }

            return Directory.GetFiles(dir, "*.json").Select(Path.GetFileNameWithoutExtension).ToList();
        }

        public bool Exists(string name) => File.Exists(FullPath(name));

        public long Length(string name)
        {
            var info = new FileInfo(FullPath(name));
            return info.Exists ? info.Length : -1;
        }

        public string FullPath(string name) => Path.Combine(Root, name);

        public Stream Create(string name)
        {
            Directory.CreateDirectory(Root);
            return new FileStream(FullPath(name), FileMode.Create, FileAccess.Write, FileShare.None);
        }

        public Stream Open(string name) => new FileStream(FullPath(name), FileMode.Open, FileAccess.Read, FileShare.Read);

        public void Move(string from, string to)
        {
            var target = FullPath(to);
            if (File.Exists(target))
            {
                File.Delete(target);
            }

            File.Move(FullPath(from), target);
        }

        public void Delete(string name)
        {
            var path = FullPath(name);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        public IEnumerable<MediaStoredFile> Files()
        {
            if (!Directory.Exists(Root))
            {
                return Enumerable.Empty<MediaStoredFile>();
            }

            return new DirectoryInfo(Root).GetFiles().Select(f => new MediaStoredFile(f.Name, f.Length, f.LastWriteTimeUtc)).ToList();
        }
    }

    public sealed class MemoryMediaStorage : IMediaStorage
    {
        private readonly Dictionary<string, string> _texts = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, (byte[] Data, DateTime At)> _files = new Dictionary<string, (byte[], DateTime)>(StringComparer.Ordinal);
        private readonly object _gate = new object();

        public string ReadText(string key)
        {
            lock (_gate)
            {
                return _texts.TryGetValue(key, out var v) ? v : null;
            }
        }

        public void WriteText(string key, string text)
        {
            lock (_gate)
            {
                _texts[key] = text;
            }
        }

        public void DeleteText(string key)
        {
            lock (_gate)
            {
                _texts.Remove(key);
            }
        }

        public IEnumerable<string> TextKeys()
        {
            lock (_gate)
            {
                return _texts.Keys.ToList();
            }
        }

        public bool Exists(string name)
        {
            lock (_gate)
            {
                return _files.ContainsKey(name);
            }
        }

        public long Length(string name)
        {
            lock (_gate)
            {
                return _files.TryGetValue(name, out var f) ? f.Data.Length : -1;
            }
        }

        public string FullPath(string name) => "memory/" + name;

        public Stream Create(string name) => new Sink(this, name);

        public Stream Open(string name)
        {
            lock (_gate)
            {
                return new MemoryStream(_files[name].Data, false);
            }
        }

        public void Move(string from, string to)
        {
            lock (_gate)
            {
                _files[to] = _files[from];
                _files.Remove(from);
            }
        }

        public void Delete(string name)
        {
            lock (_gate)
            {
                _files.Remove(name);
            }
        }

        public IEnumerable<MediaStoredFile> Files()
        {
            lock (_gate)
            {
                return _files.Select(f => new MediaStoredFile(f.Key, f.Value.Data.Length, f.Value.At)).ToList();
            }
        }

        public void Put(string name, byte[] data, DateTime? at = null)
        {
            lock (_gate)
            {
                _files[name] = (data, at ?? DateTime.UtcNow);
            }
        }

        public byte[] Get(string name)
        {
            lock (_gate)
            {
                return _files.TryGetValue(name, out var f) ? f.Data : null;
            }
        }

        private sealed class Sink : MemoryStream
        {
            private readonly MemoryMediaStorage _owner;
            private readonly string _name;

            public Sink(MemoryMediaStorage owner, string name)
            {
                _owner = owner;
                _name = name;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _owner.Put(_name, ToArray());
                }

                base.Dispose(disposing);
            }
        }
    }

    public sealed class HttpClientMediaDownloader : IMediaDownloader
    {
        private static readonly HttpClient Shared = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };

        public async Task DownloadAsync(string url, Stream target, int timeoutSeconds, CancellationToken ct)
        {
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, timeoutSeconds)));
                using (var res = await Shared.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false))
                {
                    if (!res.IsSuccessStatusCode)
                    {
                        throw new HttpRequestException("media download failed with HTTP " + (int)res.StatusCode);
                    }

                    using (var body = await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    {
                        await body.CopyToAsync(target, 81920, cts.Token).ConfigureAwait(false);
                    }
                }
            }
        }
    }
}
