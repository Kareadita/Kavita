namespace Kavita.Models.Images;

/// <summary>
/// An IImageStep that reads the pixels out of top-to-bottom order: it measures the page before changing it, or turns it.
/// The pipeline copies the image into memory before the first one, since a file source can only be read once, in order.
/// </summary>
public interface IRandomAccessStep : IImageStep;
