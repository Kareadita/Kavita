using System;

namespace Kavita.Models.DTOs.SignalR.Bodies;

#nullable enable

public sealed record CoverUpdateProgressEventBodyDto(int LibraryId, float Progress, DateTime EventTime, string? SeriesName = null);
