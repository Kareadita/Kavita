namespace Kavita.Models.DTOs.SignalR.Bodies;

public sealed record ScrobbleSyncCompletedEventBodyDto(int SentCount, int FailedCount);
