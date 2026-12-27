using System;
using System.Diagnostics;
using Kavita.API.OpenTelemetry;
using Kavita.API.Services;
using Kavita.Models.Entities.Enums;
using Kavita.Models.Extensions;
using Kavita.Models.Images;

namespace Kavita.Services.Images;

public class ImagePipelineMetricsWrapper(IImageMetrics imageMetrics, ImagePipeline imagePipeline): IImagePipeline
{
    public ImageWriteResult Write(ImageSource source, ImageKind kind, ImagePolicy policy, string directory, string fileName) =>
        Measure(ImageOperation.Write, kind, policy.Format.ForKind(kind),
            () => imagePipeline.Write(source, kind, policy, directory, fileName));

    public ImageWriteResult Copy(string sourcePath, ImageKind kind, string directory, string fileName) =>
        Measure(ImageOperation.Copy, kind, null, () => imagePipeline.Copy(sourcePath, kind, directory, fileName));

    public ImageWriteResult Reencode(string sourcePath, ImageKind kind, ImagePolicy policy, string directory, string fileName) =>
        Measure(ImageOperation.Reencode, kind, policy.Format.ForKind(kind),
            () => imagePipeline.Reencode(sourcePath, kind, policy, directory, fileName));

    public ImageWriteResult Reencode(byte[] sourceBytes, ImageKind kind, ImagePolicy policy, string directory, string fileName) =>
        Measure(ImageOperation.Reencode, kind, policy.Format.ForKind(kind),
            () => imagePipeline.Reencode(sourceBytes, kind, policy, directory, fileName));

    public ImageRenderResult Render(ImageSource source, ImageRender render) =>
        Measure(ImageOperation.Render, null, render.Format, () => imagePipeline.Render(source, render));

    public ImageHeader? Inspect(ImageSource source) => imagePipeline.Inspect(source);

    private T Measure<T>(ImageOperation operation, ImageKind? kind, EncodeFormat? format, Func<T> action)
    {
        var sw = Stopwatch.StartNew();
        Exception? exception = null;
        try
        {
            return action.Invoke();
        }
        catch (Exception ex)
        {
            exception = ex;
            throw;
        }
        finally
        {
            sw.Stop();
            imageMetrics.ImageFinished(operation, kind, format, sw.Elapsed, exception);
        }
    }
}
