using System;
using System.Collections.Generic;

namespace AskPearlsCS_DAL.DBModels;

public partial class AskpearlsPortalApplicationStatusList
{
    public long PortalStatusId { get; set; }

    public Guid RowViewTokenId { get; set; }

    public string? RowDataTokenId { get; set; }

    public string PortalStatusCode { get; set; } = null!;

    public string? MaintenanceTitle { get; set; }

    public string? MaintenanceMessage { get; set; }

    public DateTime? MaintenanceStartAtUtc { get; set; }

    public DateTime? MaintenanceEndAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }
}
