using System.Collections.Concurrent;
using System.IO.Compression;

namespace RaidReplay.Plugin;

/// <summary>Writes lines on its own thread and compresses the file at the end.</summary>
internal sealed class RecordingFile
{
    private const string Plain = ".jsonl";
    private readonly BlockingCollection<string> _lines = new(20_000);
    private readonly string _path;
    private volatile string? _error;

    private RecordingFile(string path)
    {
        _path = path;
        new Thread(Run) { IsBackground = true, Name = "Raid replay", Priority = ThreadPriority.BelowNormal }.Start();
    }

    /// <summary>Why writing stopped, or null.</summary>
    public string? Error => _error;

    public static string Folder => Path.Combine(BepInEx.Paths.BepInExRootPath, "Outrider3dReplay", "recordings");

    public static RecordingFile Create(string name, int keep)
    {
        Directory.CreateDirectory(Folder);
        foreach (FileInfo old in new DirectoryInfo(Folder).GetFiles("*" + Plain + "*").OrderByDescending(file => file.LastWriteTimeUtc).Skip(keep - 1))
        {
            old.Delete();
        }

        return new RecordingFile(Path.Combine(Folder, name + Plain));
    }

    /// <summary>Never waits: with a full queue the line is lost.</summary>
    public void Add(string line)
    {
        if (!_lines.IsAddingCompleted)
        {
            _lines.TryAdd(line);
        }
    }

    public void Close() => _lines.CompleteAdding();

    private void Run()
    {
        try
        {
            using (var writer = new StreamWriter(File.Create(_path)))
            {
                DateTime flushed = DateTime.UtcNow;
                foreach (string line in _lines.GetConsumingEnumerable())
                {
                    writer.Write(line);
                    writer.Write('\n');
                    if (DateTime.UtcNow - flushed > TimeSpan.FromSeconds(2))
                    {
                        writer.Flush();
                        flushed = DateTime.UtcNow;
                    }
                }
            }

            string packed = _path + ".gz", unfinished = packed + ".tmp";
            using (FileStream from = File.OpenRead(_path))
            using (var to = new GZipStream(File.Create(unfinished), CompressionLevel.Optimal))
            {
                from.CopyTo(to);
            }

            File.Move(unfinished, packed, true);
            File.Delete(_path);
        }
        catch (Exception error)
        {
            _error = error.Message;
        }
    }
}
