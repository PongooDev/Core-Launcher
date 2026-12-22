using System.Text;
using Core.Launcher.Hosting.Logging;

namespace Core.Launcher.Tests;

public sealed class LogTailTests
{
    [Fact]
    public void ALogThatCannotBeOpenedYetIsTriedAgain()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("Server_log_1.txt");
        var lines = new List<string>();
        var tail = new LogTail(path, lines.Add);
        // Opening a folder is refused like a file Windows is still deleting (access denied, not a sharing violation).
        Directory.CreateDirectory(path);
        tail.Poll();

        Directory.Delete(path);
        File.WriteAllText(path, "hello\n");
        tail.Poll();
        tail.Close();

        Assert.Equal(["hello"], lines);
    }

    [Fact]
    public void AFullDiskDoesNotStopWhoeverWritesTheLog()
    {
        var disk = new FullDisk();
        var log = new LogChannel("Launcher", disk);
        log.Write("one");
        disk.Full = true;

        // The server pool's timer and the backend's output write here: an exception there ends the launcher.
        log.Write("two");
        log.Write("three");
        log.Dispose();
        log.Write("four");

        var lines = log.Snapshot();
        Assert.Equal(["one", "two", "three", "four"], lines.Where(line => !line.StartsWith("(launcher)", StringComparison.Ordinal)));
        Assert.Contains("There is not enough space on the disk", Assert.Single(lines, line => line.StartsWith("(launcher)", StringComparison.Ordinal)));
    }

    private sealed class FullDisk : MemoryStream
    {
        public bool Full { get; set; }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (Full)
            {
                throw new IOException("There is not enough space on the disk.");
            }

            base.Write(buffer.ToArray(), 0, buffer.Length); // the span overload would come back here
        }
    }

    [Fact]
    public void ReadsLinesAsTheyAreAppendedAndSkipsTheBom()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("Server_log_1.txt");
        var lines = new List<string>();
        var tail = new LogTail(path, lines.Add);

        tail.Poll();
        Assert.Empty(lines);

        // CoreV2's log is opened "w, ccs=UTF-8": a BOM, then whole lines, flushed one by one.
        using var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        writer.Write(Encoding.UTF8.GetPreamble());
        Write(writer, "[10:00:00.000] [Info] first\n[10:00:00.001] [Info] sec");
        tail.Poll();
        Assert.Equal(["[10:00:00.000] [Info] first"], lines);

        Write(writer, "ond\r\n[10:00:01.000] [Info] Server ready: World\n");
        tail.Poll();
        Assert.Equal(["[10:00:00.000] [Info] first", "[10:00:00.001] [Info] second", "[10:00:01.000] [Info] Server ready: World"], lines);
    }

    [Fact]
    public void KeepsMultibyteCharactersSplitAcrossReads()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("log.txt");
        var lines = new List<string>();
        var tail = new LogTail(path, lines.Add);
        var bytes = Encoding.UTF8.GetBytes("café ✓\n");

        using var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        writer.Write(bytes, 0, 4);
        writer.Flush();
        tail.Poll();
        writer.Write(bytes, 4, bytes.Length - 4);
        writer.Flush();
        tail.Poll();

        Assert.Equal(["café ✓"], lines);
    }

    [Fact]
    public void FinalPollFlushesAnUnterminatedLine()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("log.txt");
        File.WriteAllText(path, "last words");
        var lines = new List<string>();
        var tail = new LogTail(path, lines.Add);

        tail.Poll();
        Assert.Empty(lines);
        tail.Poll(final: true);
        Assert.Equal(["last words"], lines);
    }

    [Fact]
    public void ReportsAWriterThatAllowsNoReaders()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("log.txt");
        var tail = new LogTail(path, _ => { });

        using (new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            tail.Poll();
            Assert.True(tail.Locked);
        }

        tail.Poll();
        Assert.False(tail.Locked);
    }

    [Fact]
    public void StaysOpenBetweenPollsWithoutHinderingTheWriterOrTheMove()
    {
        using var folder = new TempFolder();
        var path = folder.Combine("Server_log_1.txt");
        var lines = new List<string>();
        var tail = new LogTail(path, lines.Add);

        using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete))
        {
            Write(writer, "one\n");
            tail.Poll();
            Write(writer, "two\n");
            tail.Poll();
        }

        // A writer that starts the file over (the same name, truncated) is read from its start again.
        using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
        {
            Write(writer, "3\n");
            tail.Poll();
        }

        Assert.Equal(["one", "two", "3"], lines);
        tail.Close();
        File.Move(path, folder.Combine("moved.txt"));
        Assert.True(File.Exists(folder.Combine("moved.txt")));
    }

    private static void Write(FileStream stream, string text)
    {
        stream.Write(Encoding.UTF8.GetBytes(text));
        stream.Flush();
    }
}
