namespace ActionTracker.Application.Features.DataSync;

/// <summary>
/// Outcome returned by an <see cref="IDataSyncJobHandler"/> on success. The counts are null when the job does not
/// report them (the weekly snapshot: its counts would include projects a reader of the run history may not see).
/// </summary>
public sealed record DataSyncResult(int? RowsRead, int? RowsWritten, string Message);
