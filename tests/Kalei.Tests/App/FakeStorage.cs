using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace Kalei.Tests.App;

/// <summary>The data of a simulated drag. Storage items cannot be implemented by user code, so the files and folders come from the window's own storage provider.</summary>
internal static class FakeStorage
{
    public static async Task<IStorageItem> FileAsync(TopLevel window, string path) =>
        await window.StorageProvider.TryGetFileFromPathAsync(new Uri(path)) ?? throw new FileNotFoundException(path);

    public static async Task<IStorageItem> FolderAsync(TopLevel window, string path) =>
        await window.StorageProvider.TryGetFolderFromPathAsync(new Uri(path)) ?? throw new DirectoryNotFoundException(path);

    public static DataTransfer Drag(params IStorageItem[] items)
    {
        var data = new DataTransfer();
        foreach (var item in items)
        {
            data.Add(DataTransferItem.CreateFile(item));
        }

        return data;
    }

    public static DataTransfer Text(string text)
    {
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(text));
        return data;
    }
}
