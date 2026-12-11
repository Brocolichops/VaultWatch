namespace VaultWatch;

public sealed record DeviceAlert(string DeviceId, string ModuleName, string Status, string Details, DateTime ReportedAt);
