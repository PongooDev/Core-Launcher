using System.Text;

namespace Core.Launcher.Hosting.Logging;

/// <summary>
/// Follows a log file another process is writing, line by line, from its first byte. The file stays open between polls
/// (shared for read, write and delete, so the writer and a later move aren't hindered): reopening it every poll cost a
/// file open, and often an antivirus scan of the growing log, several times a second for every running server.
/// </summary>
public sealed class LogTail
{
    private const int SharingViolation = unchecked((int)0x80070020);

    private readonly string _path;
    private readonly Action<string> _line;
    private readonly Decoder _decoder = new UTF8Encoding(false).GetDecoder();
    private readonly StringBuilder _partial = new();
    private readonly byte[] _buffer = new byte[64 * 1024];
    private readonly char[] _chars = new char[64 * 1024 + 1];
    private FileStream? _stream;
    private long _position;
    private bool _bomChecked;

    public LogTail(string path, Action<string> line)
    {
        _path = path;
        _line = line;
    }

    public string FilePath => _path;

    /// <summary>True once the file was there but couldn't be opened because its writer allows no readers.</summary>
    public bool Locked { get; private set; }

    public bool Exists => File.Exists(_path);

    /// <summary>Reads whatever was appended since the last call. <paramref name="final"/> also flushes an unterminated last line.</summary>
    public void Poll(bool final = false)
    {
        try
        {
            var stream = _stream ??= new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            Locked = false;
            if (stream.Length < _position)
            {
                _position = 0;
                _bomChecked = false;
                _partial.Clear();
                _decoder.Reset();
            }

            stream.Position = _position;
            int read;
            while ((read = stream.Read(_buffer, 0, _buffer.Length)) > 0)
            {
                var offset = 0;
                if (!_bomChecked)
                {
                    _bomChecked = true;
                    if (read >= 3 && _buffer[0] == 0xEF && _buffer[1] == 0xBB && _buffer[2] == 0xBF)
                    {
                        offset = 3;
                    }
                }

                _position += read;
                var count = _decoder.GetChars(_buffer, offset, read - offset, _chars, 0);
                Split(count);
            }
        }
        catch (FileNotFoundException)
        {
        }
        catch (DirectoryNotFoundException)
        {
        }
        catch (IOException exception) when (exception.HResult == SharingViolation)
        {
            Locked = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Tried again at the next poll. Thrown, it ended the game's follow task, which the server pool takes for an exit.
        }

        if (final && _partial.Length > 0)
        {
            _line(_partial.ToString());
            _partial.Clear();
        }
    }

    /// <summary>Lets go of the file (before it is moved); a later <see cref="Poll"/> opens it again where it left off.</summary>
    public void Close()
    {
        _stream?.Dispose();
        _stream = null;
    }

    private void Split(int count)
    {
        var start = 0;
        for (var index = 0; index < count; ++index)
        {
            if (_chars[index] != '\n')
            {
                continue;
            }

            _partial.Append(_chars, start, index - start);
            if (_partial.Length > 0 && _partial[^1] == '\r')
            {
                _partial.Length--;
            }

            _line(_partial.ToString());
            _partial.Clear();
            start = index + 1;
        }

        _partial.Append(_chars, start, count - start);
    }
}
