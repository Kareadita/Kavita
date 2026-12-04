namespace Kavita.Models.Images;

/// <summary>
/// A step that picks part of the page or turns it, in full-size pixels. Only runs before the resize when it is at
/// the start of the step list
/// </summary>
/// <example>[RegionStep(right half), FitWithinStep, CropMarginsStep]: the half is cut from the full page, then fitted</example>
public interface ISourceStep : IImageStep;
