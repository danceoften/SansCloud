using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;
using System;
using System.IO;
using System.Linq;

public static class MediaMetadataHelper
{
    public static DateTime? TryGetCaptureDate(string filePath)
    {
        try
        {
            var directories = ImageMetadataReader.ReadMetadata(filePath);

            var subIfd = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
            if (subIfd != null)
            {
                if (subIfd.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out DateTime original) && IsValidDate(original))
                    return original;

                if (subIfd.TryGetDateTime(ExifDirectoryBase.TagDateTimeDigitized, out DateTime digitized) && IsValidDate(digitized))
                    return digitized;
            }

            var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
            if (ifd0 != null && ifd0.TryGetDateTime(ExifDirectoryBase.TagDateTime, out DateTime ifdDate) && IsValidDate(ifdDate))
                return ifdDate;

            var qtHeader = directories.OfType<QuickTimeMovieHeaderDirectory>().FirstOrDefault();
            if (qtHeader != null && qtHeader.TryGetDateTime(QuickTimeMovieHeaderDirectory.TagCreated, out DateTime created) && IsValidDate(created))
                return created;

            return null;
        }
        catch (ImageProcessingException)
        {
            // Formato non supportato o privo di metadati riconosciuti (es. .nomedia)
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool IsValidDate(DateTime date)
    {
        // Evita date segnaposto (es. epoch QuickTime 1904-01-01)
        return date.Year >= 2000 && date <= DateTime.Now.AddDays(1);
    }
}
