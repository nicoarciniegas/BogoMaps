using Android.Graphics;
using Android.Media;

namespace BogoMaps.Platforms.Android;

/// <summary>Reduce, endereza y vuelve a codificar fotos como JPG. Al recodificar no se copian los metadatos EXIF.</summary>
public static class PhotoCompressor
{
    public static Task CompressAsync(string source, string destination, int maxSide, int quality) => Task.Run(() =>
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(source, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0) throw new InvalidDataException("El archivo no es una imagen válida.");
        var sample = 1;
        while (Math.Max(bounds.OutWidth, bounds.OutHeight) / (sample * 2) >= maxSide) sample *= 2;
        using var decoded = BitmapFactory.DecodeFile(source, new BitmapFactory.Options { InSampleSize = sample })
            ?? throw new InvalidDataException("No se pudo leer la imagen.");
        // La cámara guarda la rotación en el EXIF; como el EXIF se descarta, se aplica aquí.
        var rotation = new ExifInterface(source).GetAttributeInt(ExifInterface.TagOrientation, 1) switch { 6 => 90, 3 => 180, 8 => 270, _ => 0 };
        var scale = Math.Min(1f, maxSide / (float)Math.Max(decoded.Width, decoded.Height));
        using var matrix = new Matrix();
        matrix.PostScale(scale, scale);
        if (rotation != 0) matrix.PostRotate(rotation);
        using var result = Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, matrix, true);
        using var output = File.Create(destination);
        if (!result.Compress(Bitmap.CompressFormat.Jpeg!, quality, output)) throw new IOException("No se pudo guardar la foto.");
    });
}
