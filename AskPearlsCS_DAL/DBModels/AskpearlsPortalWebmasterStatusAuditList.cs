using System;
using System.Collections.Generic;

namespace AskPearlsCS_DAL.DBModels;

public partial class AskpearlsPortalWebmasterStatusAuditList
{
    public long AuditId { get; set; }

    public string ActorSubject { get; set; } = null!;

    public string PreviousCode { get; set; } = null!;

    public string NewCode { get; set; } = null!;

    public string PreviousSnapshot { get; set; } = null!;

    public string NewSnapshot { get; set; } = null!;

    public DateTime ChangedAtUtc { get; set; }
}
