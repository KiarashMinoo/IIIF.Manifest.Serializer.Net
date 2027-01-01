using System.Text;
using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Media;
using Microsoft.Maui.Storage;

namespace IIIF.Manifests.Serializer.Editor.Maui;

/// <summary>What an editor asks the user and the device. Replaced by tests, since there is neither.</summary>
/// <param name="owner">A view on the page that shows the questions.</param>
internal class EditorDialogs(Element owner)
{
    private Page? OwnerPage
    {
        get
        {
            Element? element = owner;
            while (element is not null and not Page) element = element.Parent;
            return (Page?)element;
        }
    }

    /// <summary>Returns the text of the selected entry, or something else if there is none.</summary>
    public virtual async Task<string?> ChooseAsync(string title, string cancel, string[] entries)
    {
        return OwnerPage is { } page ? await page.DisplayActionSheetAsync(title, cancel, null, entries) : null;
    }

    /// <summary>Returns null if the user cancels.</summary>
    public virtual async Task<string?> AskForUrlAsync(string title, string message, string accept, string cancel)
    {
        return OwnerPage is { } page ? await page.DisplayPromptAsync(title, message, accept, cancel, "https://", keyboard: Keyboard.Url) : null;
    }

    public virtual async Task ShowErrorAsync(string title, string message, string close)
    {
        if (OwnerPage is { } page) await page.DisplayAlertAsync(title, message, close);
    }

    /// <summary>Returns null if the user cancels.</summary>
    public virtual async Task<ImageFile?> PickFileAsync()
    {
        return await ReadAsync(await FilePicker.Default.PickAsync(PickOptions.Images));
    }

    /// <summary>Returns null if the user cancels.</summary>
    public virtual async Task<ImageFile?> PickPhotoAsync()
    {
        return await ReadAsync((await MediaPicker.Default.PickPhotosAsync(CreatePhotoOptions(OperatingSystem.IsIOS()))).FirstOrDefault());
    }

    /// <summary>Lets the user choose where to save or send a file.</summary>
    public virtual async Task ShareAsync(string title, string fileName, string content)
    {
        var path = System.IO.Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllTextAsync(path, content, new UTF8Encoding(false));
        await Share.Default.RequestAsync(new ShareFileRequest(title, new ShareFile(path, "application/json")));
    }

    /// <summary>
    ///     iPhones take HEIC photos, which viewers can't show. MAUI turns them into JPEG files only if it has to compress them
    ///     (from 95 on, into PNG files). It has to turn them upright then, and would otherwise keep the old orientation in
    ///     the metadata, so that they are turned twice.
    /// </summary>
    internal static MediaPickerOptions CreatePhotoOptions(bool isIos)
    {
        return isIos
            ? new MediaPickerOptions { SelectionLimit = 1, CompressionQuality = 94, RotateImage = true, PreserveMetaData = false }
            : new MediaPickerOptions { SelectionLimit = 1 };
    }

    private static async Task<ImageFile?> ReadAsync(FileResult? file)
    {
        if (file is null) return null;

        await using var stream = await file.OpenReadAsync();
        using var data = new MemoryStream();
        await stream.CopyToAsync(data);
        return new ImageFile(file.FileName, data.ToArray());
    }
}
