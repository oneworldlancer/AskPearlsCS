namespace AskPearlsCS_DOMAIN.app_ContractsManager;
public sealed record DomainQuotaDto(string PlanCode, long Used, long? Limit, long? Remaining);
public sealed record DomainEntryDto(string Domain, string DomainTokenId, string VerificationStatus, DateTime? VerifiedAtUtc);
public sealed record DomainChallengeDto(string Domain, string VerificationStatus, string RecordType, string Host, string Value, DateTime ExpiresAtUtc);
public sealed record DomainRemovalRequest(string? ConfirmationToken);
public sealed record DomainRemovalWidgetDto(string PublicKey, string Name);
public sealed record DomainRemovalImpactDto(string Domain, string WidgetName, IReadOnlyList<DomainRemovalWidgetDto> OtherWidgets, bool ReleasesDomain, DomainQuotaDto Quota, long UsedAfter, string ConfirmationToken);
