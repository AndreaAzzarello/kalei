using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Kalei.Core.Broker;
using Kalei.Core.Ipc;
using Kalei.Tests.Platform;
using Microsoft.Win32.SafeHandles;
using Xunit;

namespace Kalei.Tests.Broker;

public sealed class FileBrokerTests : IDisposable
{
    private readonly TempFolder _root = new();
    private readonly FileBroker _broker;

    public FileBrokerTests()
    {
        Directory.CreateDirectory(OutputFolder);
        _broker = new FileBroker(new ConversionJournal(JournalFolder));
    }

    private string JournalFolder => _root.Combine("data", "journal");

    private string OutputFolder => _root.Combine("out");

    public void Dispose()
    {
        ReparsePoints.RemoveDeny(OutputFolder);
        _root.Dispose();
    }

    private string MakeSource(string name = "photo.png", string? folder = null, int size = 200_000) =>
        PngFile.Make(folder ?? _root.Path, name, size);

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static long Write(SafeFileHandle output, byte[] bytes)
    {
        RandomAccess.Write(output, bytes, 0);
        return bytes.Length;
    }

    private static string[] Debris(string folder) => [.. Directory.GetFileSystemEntries(folder, ".kalei-*")];

    private void AssertNothingLeft()
    {
        Assert.Empty(Debris(OutputFolder));
        Assert.Empty(Directory.Exists(JournalFolder) ? Directory.GetFiles(JournalFolder) : []);
    }

    private BrokeredConversion Open(string source, string? outputFolder = null) =>
        _broker.Open(source, outputFolder ?? OutputFolder, "png", "webp");

    [Fact]
    public void A_Conversion_writes_the_Output_next_to_nothing_else_and_leaves_the_Source_byte_identical()
    {
        var source = MakeSource();
        var before = Hash(source);

        string final;
        using (var job = Open(source))
        {
            Assert.Equal(200_000, job.SourceLength);
            Assert.Single(Debris(OutputFolder));
            final = job.Commit(Write(job.Output, [1, 2, 3]));
        }

        Assert.Equal(Path.Combine(OutputFolder, "photo.webp"), final);
        Assert.Equal<byte>([1, 2, 3], File.ReadAllBytes(final));
        Assert.Equal(before, Hash(source));
        AssertNothingLeft();
    }

    [Fact]
    public void While_a_Conversion_runs_the_Source_cannot_be_changed_replaced_or_deleted()
    {
        var source = MakeSource();
        using (Open(source))
        {
            Assert.Throws<IOException>(() => File.Delete(source));
            Assert.Throws<IOException>(() => File.WriteAllText(source, "x"));
            Assert.ThrowsAny<Exception>(() => File.Move(MakeSource("other.png"), source, overwrite: true));
        }

        File.Delete(source); // closed again
    }

    [Fact]
    public void The_Worker_finds_the_Source_at_its_start_after_the_header_was_read()
    {
        var source = MakeSource();
        using var job = Open(source);

        // What the Worker does with an inherited handle: a stream over it, with no Seek (Kalei.Worker.Builtin, Program.Open).
        using var workerSide = new FileStream(new SafeFileHandle(job.Source.DangerousGetHandle(), ownsHandle: false), FileAccess.Read, bufferSize: 1, isAsync: false);
        var first = new byte[16];
        Assert.Equal(16, workerSide.Read(first));
        Assert.Equal(File.ReadAllBytes(source)[..16], first);
    }

    [Fact]
    public void A_file_that_is_not_the_expected_Format_is_E_FORMAT_and_leaves_nothing()
    {
        var source = MakeSource();

        var e = Assert.Throws<BrokerException>(() => _broker.Open(source, OutputFolder, "jpg", "webp"));

        Assert.Equal(ErrorCode.Format, e.Code);
        Assert.Equal(BrokerReason.FormatMismatch, e.Reason);
        AssertNothingLeft();
        File.Delete(source); // handle closed
    }

    [Fact]
    public void A_Source_that_another_program_has_open_for_writing_is_E_IO_Source_in_use_and_leaves_nothing()
    {
        var source = MakeSource();
        using var writer = new FileStream(source, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);

        var e = Assert.Throws<BrokerException>(() => Open(source));

        Assert.Equal(ErrorCode.Io, e.Code);
        Assert.Equal(BrokerReason.SourceInUse, e.Reason);
        AssertNothingLeft();
    }

    [Fact]
    public void A_Source_that_has_vanished_is_E_IO_and_leaves_nothing()
    {
        var e = Assert.Throws<BrokerException>(() => Open(Path.Combine(_root.Path, "gone.png")));

        Assert.Equal((ErrorCode.Io, BrokerReason.SourceMissing), (e.Code, e.Reason));
        AssertNothingLeft();
    }

    [Fact]
    public void A_read_only_Source_is_converted_and_stays_read_only_and_unchanged()
    {
        var source = MakeSource();
        File.SetAttributes(source, FileAttributes.ReadOnly);
        var before = Hash(source);

        using (var job = Open(source))
        {
            job.Commit(Write(job.Output, [1]));
        }

        Assert.Equal(before, Hash(source));
        Assert.True(File.GetAttributes(source).HasFlag(FileAttributes.ReadOnly));
        File.SetAttributes(source, FileAttributes.Normal);
    }

    [Fact]
    public void Cancel_error_and_timeout_remove_the_partial_Output_and_the_entry()
    {
        var source = MakeSource();

        using (var job = Open(source))
        {
            Write(job.Output, new byte[10_000]);
            job.Abort();
            job.Abort(); // twice is safe
        }

        using (var job = Open(source))
        {
            Write(job.Output, new byte[10_000]);
        } // disposed without Commit

        AssertNothingLeft();
        Assert.Empty(Directory.GetFiles(OutputFolder));
    }

    [Fact]
    public void A_temporary_file_that_cannot_be_deleted_keeps_its_entry_for_the_next_start()
    {
        using var job = Open(MakeSource());
        var temp = Debris(OutputFolder).Single();
        using var lingering = Native.Duplicate(job.Output); // stands in for a Worker or a scanner that still holds the file

        job.Abort();

        Assert.True(File.Exists(temp));
        Assert.Single(Directory.GetFiles(JournalFolder));
        lingering.Dispose();
        Assert.Equal(1, new ConversionJournal(JournalFolder).Recover());
        AssertNothingLeft();
    }

    [Fact]
    public void A_Result_that_does_not_match_the_file_ends_in_E_PROTOCOL_with_no_final_file()
    {
        var source = MakeSource();
        using var job = Open(source);
        Write(job.Output, [1, 2, 3, 4, 5]);

        var e = Assert.Throws<BrokerException>(() => job.Commit(6));

        Assert.Equal((ErrorCode.Protocol, BrokerReason.OutputLengthMismatch), (e.Code, e.Reason));
        AssertNothingLeft();
        Assert.Empty(Directory.GetFiles(OutputFolder));
    }

    [Fact]
    public void A_name_already_taken_gets_a_number_and_the_old_file_is_untouched()
    {
        var source = MakeSource();
        var taken = Path.Combine(OutputFolder, "photo.webp");
        File.WriteAllText(taken, "mine");
        File.SetAttributes(taken, FileAttributes.ReadOnly);
        Directory.CreateDirectory(Path.Combine(OutputFolder, "photo (1).webp")); // a folder holds the next name too

        string final;
        using (var job = Open(source))
        {
            final = job.Commit(Write(job.Output, [9]));
        }

        Assert.Equal(Path.Combine(OutputFolder, "photo (2).webp"), final);
        Assert.Equal("mine", File.ReadAllText(taken));
        File.SetAttributes(taken, FileAttributes.Normal);
    }

    [Fact]
    public void Source_and_Output_in_the_same_folder_never_overwrite_the_Source()
    {
        var source = MakeSource("photo.png", OutputFolder);
        var before = Hash(source);

        string final;
        using (var job = _broker.Open(source, OutputFolder, "png", "png"))
        {
            final = job.Commit(Write(job.Output, [1]));
        }

        Assert.Equal(Path.Combine(OutputFolder, "photo (1).png"), final);
        Assert.Equal(before, Hash(source));
    }

    [Fact]
    public async Task Many_Conversions_with_the_same_name_all_get_a_different_name()
    {
        var source = MakeSource();
        var tasks = Enumerable.Range(0, 40).Select(i => Task.Run(() =>
        {
            using var job = Open(source);
            return job.Commit(Write(job.Output, [(byte)i]));
        }));

        var names = await Task.WhenAll(tasks);

        Assert.Equal(40, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(Enumerable.Range(0, 40).Select(i => (byte)i), names.Select(n => File.ReadAllBytes(n)[0]).Order());
        AssertNothingLeft();
    }

    [Fact]
    public void A_name_held_by_a_junction_or_a_link_is_never_followed_or_replaced()
    {
        var source = MakeSource();
        var precious = _root.Combine("precious");
        Directory.CreateDirectory(precious);
        var preciousFile = _root.Combine("precious.txt");
        File.WriteAllText(preciousFile, "keep");
        Assert.SkipUnless(
            ReparsePoints.TryJunction(Path.Combine(OutputFolder, "photo.webp"), precious)
            && ReparsePoints.TryFileSymlink(Path.Combine(OutputFolder, "photo (1).webp"), preciousFile)
            && ReparsePoints.TryFileSymlink(Path.Combine(OutputFolder, "photo (2).webp"), _root.Combine("nowhere.bin")), // dangling
            "no junction or symbolic link here");

        string final;
        using (var job = Open(source))
        {
            final = job.Commit(Write(job.Output, [7]));
        }

        Assert.Equal(Path.Combine(OutputFolder, "photo (3).webp"), final);
        Assert.Equal("keep", File.ReadAllText(preciousFile));
        Assert.Empty(Directory.GetFileSystemEntries(precious));
        Assert.False(File.Exists(_root.Combine("nowhere.bin")));
        Directory.Delete(Path.Combine(OutputFolder, "photo.webp")); // the junction itself: the folder clean-up cannot remove it
    }

    [Fact]
    public void Measured_CreateNew_follows_a_dangling_link_so_the_temporary_name_must_be_a_random_guid()
    {
        var link = Path.Combine(OutputFolder, "x.tmp");
        var behind = _root.Combine("behind.bin");
        Assert.SkipUnless(ReparsePoints.TryFileSymlink(link, behind), "no symbolic link privilege");

        File.OpenHandle(link, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None).Dispose();

        // Exclusive creation does not protect against a link placed beforehand; an unguessable name does (122 random bits).
        Assert.True(File.Exists(behind));
        Assert.Matches("^\\.kalei-[0-9a-f]{32}\\.tmp$", ConversionJournal.TempName(Guid.NewGuid()));
    }

    [Fact]
    public void An_Output_folder_that_is_a_junction_is_followed_because_the_user_chose_it()
    {
        var source = MakeSource();
        var real = _root.Combine("real");
        Directory.CreateDirectory(real);
        var junction = _root.Combine("via-junction");
        Assert.SkipUnless(ReparsePoints.TryJunction(junction, real), "no junction here");

        string final;
        using (var job = Open(source, junction))
        {
            final = job.Commit(Write(job.Output, [5]));
        }

        Assert.True(File.Exists(Path.Combine(real, "photo.webp")));
        Assert.Equal(Path.Combine(junction, "photo.webp"), final);
        Directory.Delete(junction); // the link only: the folder clean-up would trip over a dangling junction
    }

    [Fact]
    public void A_folder_that_does_not_exist_is_E_IO_and_is_not_created()
    {
        var missing = _root.Combine("not-there");

        var e = Assert.Throws<BrokerException>(() => Open(MakeSource(), missing));

        Assert.Equal(BrokerReason.OutputFolderMissing, e.Reason);
        Assert.False(Directory.Exists(missing));
        AssertNothingLeft();
    }

    [Fact]
    public void A_folder_the_user_cannot_write_to_is_E_IO_and_leaves_nothing()
    {
        Assert.SkipUnless(ReparsePoints.TryDenyCreate(OutputFolder), "icacls not available");

        var e = Assert.Throws<BrokerException>(() => Open(MakeSource()));

        Assert.Equal((ErrorCode.Io, BrokerReason.OutputUnwritable), (e.Code, e.Reason));
        Assert.Empty(Directory.Exists(JournalFolder) ? Directory.GetFiles(JournalFolder) : []);
        ReparsePoints.RemoveDeny(OutputFolder);
        Assert.Empty(Directory.GetFileSystemEntries(OutputFolder));
    }

    [Fact]
    public void A_path_that_cannot_exist_is_E_IO()
    {
        var e = Assert.Throws<BrokerException>(() => Open(MakeSource(), Path.Combine(_root.Path, new string('a', 40_000))));

        Assert.Equal(BrokerReason.PathTooLong, e.Reason);
    }

    [Theory]
    [InlineData(0x80070070u, BrokerReason.DiskFull)]
    [InlineData(0x80070027u, BrokerReason.DiskFull)]
    [InlineData(0x80070020u, BrokerReason.SourceInUse)]
    [InlineData(0x80070005u, BrokerReason.OutputUnwritable)]
    public void Operating_system_errors_map_to_E_IO_with_their_reason(uint hresult, BrokerReason expected)
    {
        var e = BrokerException.FromIo(new IOException("C:\\secret\\path", unchecked((int)hresult)), BrokerReason.OutputUnwritable);

        Assert.Equal((ErrorCode.Io, expected), (e.Code, e.Reason));
        Assert.DoesNotContain("secret", e.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Long_paths_spaces_and_Unicode_work()
    {
        var deep = Path.Combine(OutputFolder, new string('d', 90), new string('e', 90), new string('f', 90), "cartella con spazi è 日本語");
        Directory.CreateDirectory(deep);
        Assert.True(deep.Length > 300);
        var source = MakeSource("foto è 日本語 ü [1] .png", deep);

        string final;
        using (var job = Open(source, deep))
        {
            final = job.Commit(Write(job.Output, [1]));
        }

        Assert.Equal(Path.Combine(deep, "foto è 日本語 ü [1].webp"), final);
        Assert.Empty(Debris(deep));
    }

    [Fact]
    public void A_Source_name_with_tricks_still_lands_inside_the_Output_folder_with_the_target_extension()
    {
        var source = MakeSource("CON.png");

        string final;
        using (var job = Open(source))
        {
            final = job.Commit(Write(job.Output, [1]));
        }

        Assert.Equal(Path.Combine(OutputFolder, "_CON.webp"), final);
    }

    [Fact]
    public void A_bad_target_Format_is_a_bug_of_the_caller_not_an_I_O_error()
    {
        Assert.Throws<ArgumentException>(() => _broker.Open(MakeSource(), OutputFolder, "png", "../x"));
        AssertNothingLeft();
    }
}

#pragma warning disable SYSLIB1054, CA5392
internal static class Native
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DuplicateHandle(IntPtr sourceProcess, SafeFileHandle source, IntPtr targetProcess, out SafeFileHandle target, uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint options);

    /// <summary>A second handle to the same open file (DUPLICATE_SAME_ACCESS): the file stays open after the first one is closed.</summary>
    public static SafeFileHandle Duplicate(SafeFileHandle handle) =>
        DuplicateHandle(GetCurrentProcess(), handle, GetCurrentProcess(), out var copy, 0, false, 2) ? copy : throw new IOException("DuplicateHandle failed");
}
