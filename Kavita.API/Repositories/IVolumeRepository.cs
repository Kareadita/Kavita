using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Kavita.Models.DTOs;
using Kavita.Models.DTOs.Theme;
using Kavita.Models.Entities;
using Kavita.Models.Entities.Enums;

namespace Kavita.API.Repositories;

[Flags]
public enum VolumeIncludes
{
    None = 1 << 0,
    Chapters = 1 << 1,
    People = 1 << 2,
    Tags = 1 << 3,
    /// <summary>
    /// This will include Chapters by default
    /// </summary>
    Files = 1 << 4,
    CoverImageFile = 1 << 5,
}

public interface IVolumeRepository
{
    void Add(Volume volume);
    void Update(Volume volume);
    void Remove(Volume volume);
    void Remove(IList<Volume> volumes);
    /// <summary>
    /// Points reading list items, bookmarks, reading history, remap rules, annotations and table of contents entries
    /// at another volume, so deleting the first one doesn't cascade them away. Runs immediately, outside the unit of work
    /// </summary>
    Task MoveDependentsAsync(int fromVolumeId, int toVolumeId, CancellationToken ct = default);
    Task<IList<MangaFile>> GetFilesForVolume(int volumeId, CancellationToken ct = default);
    Task<string?> GetVolumeCoverImageAsync(int volumeId, CancellationToken ct = default);
    Task<List<int>> GetChapterIdsByVolumeIds(int seriesId, IReadOnlyList<int> volumeIds, CancellationToken ct = default);
    Task<IList<VolumeDto>> GetVolumesDtoAsync(int seriesId, int userId, VolumeIncludes includes = VolumeIncludes.Chapters, CancellationToken ct = default);
    Task<List<VolumeDto>> GetVolumesDtosAsync(IEnumerable<int> volumeIds, CancellationToken ct = default);
    Task<Volume?> GetVolumeByIdAsync(int volumeId, VolumeIncludes includes = VolumeIncludes.Files, CancellationToken ct = default);
    Task<VolumeDto?> GetVolumeDtoAsync(int volumeId, int userId, CancellationToken ct = default);
    Task<IEnumerable<Volume>> GetVolumesForSeriesIdsAsync(IList<int> seriesIds, bool includeChapters = false, CancellationToken ct = default);
    Task<IEnumerable<Volume>> GetVolumesForSeriesAsync(int seriesId, VolumeIncludes includes = VolumeIncludes.Chapters | VolumeIncludes.Files,
        CancellationToken ct = default);
    Task<IList<Volume>> GetVolumesById(IList<int> volumeIds, VolumeIncludes includes = VolumeIncludes.None, CancellationToken ct = default);
    Task<long> GetFilesizeAsync(int volumeId, CancellationToken ct = default);
    Task<Dictionary<int, long>> GetFilesizesAsync(int userId, IList<int> volumeIds, CancellationToken ct = default);
    Task<ColorScapeDto?> GetColorScapeAsync(int volumeId, CancellationToken ct = default);
}
