namespace Kavita.Models.Images;

/// <summary>
/// An IImageStep that cuts part of the page away. When the first step is an <see cref="IResizeStep"/>, the pipeline
/// decodes the page larger than that step's box and runs the resize again after this step, so the cropped page still
/// fills the screen.
/// </summary>
public interface ICropStep : IRandomAccessStep;
