using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using TS4Tools.Wrappers.CasPartResource;

namespace TS4Tools.UI.ViewModels.Editors;

/// <summary>
/// ViewModel for DeformerMap preview visualization.
/// Converts deformer map data to visual representation.
/// </summary>
/// <remarks>
/// Source: legacy_references/Sims4Tools/s4pe/BuiltInValueControl.cs lines 343-425 (DeformerMapControl)
/// Source: legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 289-486 (ToBitMap)
/// </remarks>
public partial class DeformerMapViewerViewModel : ViewModelBase, IDisposable
{
    private DeformerMapResource? _resource;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentImage))]
    private Bitmap? _skinImage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentImage))]
    private Bitmap? _robeImage;

    // A replaced bitmap is released at once: its pixels are native memory the garbage collector does not count
    // (see ImageViewerViewModel.OnImageChanged). CurrentImage is notified with each change, so the view never
    // keeps drawing a released bitmap.
    partial void OnSkinImageChanged(Bitmap? oldValue, Bitmap? newValue)
    {
        if (!ReferenceEquals(oldValue, newValue)) oldValue?.Dispose();
    }

    partial void OnRobeImageChanged(Bitmap? oldValue, Bitmap? newValue)
    {
        if (!ReferenceEquals(oldValue, newValue)) oldValue?.Dispose();
    }

    /// <summary>Releases both bitmaps.</summary>
    public void Dispose()
    {
        SkinImage = null;
        RobeImage = null;
        GC.SuppressFinalize(this);
    }

    [ObservableProperty]
    private bool _showSkin = true;

    [ObservableProperty]
    private bool _showRobe;

    [ObservableProperty]
    private bool _isPreviewAvailable;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private uint _version;

    [ObservableProperty]
    private uint _width;

    [ObservableProperty]
    private uint _height;

    [ObservableProperty]
    private string _ageGender = string.Empty;

    [ObservableProperty]
    private string _physique = string.Empty;

    [ObservableProperty]
    private string _shapeOrNormals = string.Empty;

    [ObservableProperty]
    private string _robeChannel = string.Empty;

    [ObservableProperty]
    private int _scanLineCount;

    /// <summary>
    /// The currently displayed image (skin or robe based on toggle).
    /// </summary>
    public Bitmap? CurrentImage => ShowRobe ? RobeImage : SkinImage;

    partial void OnShowSkinChanged(bool value)
    {
        if (value)
        {
            ShowRobe = false;
            OnPropertyChanged(nameof(CurrentImage));
        }
    }

    partial void OnShowRobeChanged(bool value)
    {
        if (value)
        {
            ShowSkin = false;
            OnPropertyChanged(nameof(CurrentImage));
        }
    }

    /// <summary>
    /// Loads a DeformerMapResource for preview.
    /// </summary>
    public void LoadResource(DeformerMapResource resource)
    {
        _resource = resource;
        Version = resource.Version;
        Width = resource.MaxCol > 0 ? resource.MaxCol - resource.MinCol + 1 : 0;
        Height = resource.MaxRow > 0 ? resource.MaxRow - resource.MinRow + 1 : 0;
        AgeGender = resource.AgeGender.ToString();
        Physique = resource.Physique.ToString();
        ShapeOrNormals = resource.IsShapeOrNormals.ToString();
        RobeChannel = resource.HasRobeChannel.ToString();
        ScanLineCount = resource.ScanLines.Count;

        if (Width == 0 || Height == 0 || resource.ScanLines.Count == 0)
        {
            SkinImage = null;
            RobeImage = null;
            IsPreviewAvailable = false;
            StatusMessage = "No pixel data in deformer map";
            return;
        }

        try
        {
            // Decoding is shared with the image export (DeformerMapImageConverter), which ports legacy ToBitMap
            // (legacy_references/Sims4Tools/s4pi Wrappers/CASPartResource/DeformerMapResource.cs lines 296-488)
            // and range-checks every index taken from the file.
            var skin = DeformerMapImageConverter.ToImage(resource, DeformerMapImageType.Skin);
            if (skin != null)
            {
                SkinImage = CreateBitmapFromRgb(skin.Pixels, skin.Width, skin.Height);
            }

            var robe = DeformerMapImageConverter.ToImage(resource, DeformerMapImageType.Robe);
            if (robe != null)
            {
                RobeImage = CreateBitmapFromRgb(robe.Pixels, robe.Width, robe.Height);
            }

            IsPreviewAvailable = SkinImage != null || RobeImage != null;
            OnPropertyChanged(nameof(CurrentImage));

            if (IsPreviewAvailable)
            {
                StatusMessage = $"DeformerMap loaded ({Width}x{Height}, {ScanLineCount} scanlines)";
            }
            else
            {
                StatusMessage = "Failed to decode deformer map";
            }
        }
        catch (Exception ex)
        {
            SkinImage = null;
            RobeImage = null;
            IsPreviewAvailable = false;
            StatusMessage = $"Failed to decode deformer map: {ErrorText.Of(ex)}";
        }
    }

    /// <summary>
    /// Creates a WriteableBitmap from RGB24 pixel data.
    /// </summary>
    /// <remarks>
    /// The legacy code writes BMP format but we create an Avalonia bitmap directly.
    /// Note: The deformer map data is bottom-up like BMP, so we flip vertically.
    /// </remarks>
    private static WriteableBitmap? CreateBitmapFromRgb(byte[] rgbPixels, int width, int height)
    {
        if (width <= 0 || height <= 0)
            return null;

        var expectedSize = width * height * 3;
        if (rgbPixels.Length < expectedSize)
            return null;

        var bitmap = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            Avalonia.Platform.PixelFormat.Rgba8888,
            AlphaFormat.Opaque);

        using var framebuffer = bitmap.Lock();

        // Convert RGB to RGBA and flip vertically (BMP is bottom-up)
        var stride = framebuffer.RowBytes;

        for (var y = 0; y < height; y++)
        {
            // Source row from bottom (flip vertically)
            int srcY = height - 1 - y;
            var destPtr = framebuffer.Address + y * stride;

            for (var x = 0; x < width; x++)
            {
                var srcIdx = (srcY * width + x) * 3;
                var destOffset = x * 4;

                // RGB -> RGBA (add full alpha)
                Marshal.WriteByte(destPtr + destOffset, rgbPixels[srcIdx]);     // R
                Marshal.WriteByte(destPtr + destOffset + 1, rgbPixels[srcIdx + 1]); // G
                Marshal.WriteByte(destPtr + destOffset + 2, rgbPixels[srcIdx + 2]); // B
                Marshal.WriteByte(destPtr + destOffset + 3, 255);                   // A
            }
        }

        return bitmap;
    }
}
