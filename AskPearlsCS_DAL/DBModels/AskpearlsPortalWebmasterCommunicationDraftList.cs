using System;
using System.Collections.Generic;

namespace AskPearlsCS_DAL.DBModels;

public partial class AskpearlsPortalWebmasterCommunicationDraftList
{
    public long DraftId { get; set; }

    public string Channel { get; set; } = null!;

    public string Subject { get; set; } = null!;

    public string Body { get; set; } = null!;

    public string ActorSubject { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }
}
