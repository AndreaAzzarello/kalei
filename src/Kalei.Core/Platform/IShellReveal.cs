namespace Kalei.Core.Platform;

/// <summary>Shows a file in the system's file manager (Show in folder). Never throws: if the shell cannot do it, nothing happens.</summary>
public interface IShellReveal
{
    void Reveal(string path);
}
