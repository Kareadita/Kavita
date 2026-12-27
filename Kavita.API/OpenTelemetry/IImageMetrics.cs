using System;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Images;

namespace Kavita.API.OpenTelemetry;

public enum ImageOperation
{
    Write,
    Copy,
    Reencode,
    Render,
}

public interface IImageMetrics
{
    void ImageFinished(ImageOperation operation, ImageKind? kind, EncodeFormat? format, TimeSpan ran, Exception? error);
}
