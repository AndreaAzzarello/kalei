namespace Kalei.Worker.Builtin.Images;

/// <summary>The Output could not be written (disk full, a vanished folder): not a fault of the picture, so not E_CORRUPT.</summary>
internal sealed class OutputWriteException(Exception inner) : IOException("The Output could not be written.", inner);

/// <summary>
/// Passes everything to the Output file and turns a failed write into <see cref="OutputWriteException"/>. libvips reports any failure
/// of a save as one generic error; without this a full disk would look like a corrupt file.
/// </summary>
internal sealed class NotingStream(FileStream inner) : Stream
{
    public override bool CanRead => inner.CanRead;

    public override bool CanSeek => inner.CanSeek;

    public override bool CanWrite => inner.CanWrite;

    public override long Length => inner.Length;

    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    public override void Flush() => inner.Flush();

    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    public override void SetLength(long value) => inner.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count)
    {
        try
        {
            inner.Write(buffer, offset, count);
        }
        catch (IOException e)
        {
            throw new OutputWriteException(e);
        }
    }
}
