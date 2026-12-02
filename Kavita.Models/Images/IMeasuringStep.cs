namespace Kavita.Models.Images;

/// <summary>
/// An IImageStep that reads the image's pixels to decide what to change, so they are read twice.
/// The pipeline copies the image into memory before the first one, since a file source can only be read once.
/// </summary>
public interface IMeasuringStep : IImageStep;
