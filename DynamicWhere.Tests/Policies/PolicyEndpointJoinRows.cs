using DynamicWhere.ex.Enums;
using DynamicWhere.ex.Policies.Attributes;
using DynamicWhere.ex.Policies.Enums;

namespace DynamicWhere.Tests.Policies;

// The two row types PolicyBootstrap exposes for PolicyEndpointJoinTests. Declared apart from that suite,
// because the floor leg compiles the bootstrap and drops the ASP.NET Core endpoint suites.

/// <summary>An invoice row with both an open join key and a sealed <c>[DwNoJoin]</c> key.</summary>
[DwEntity(RequirePolicy = true)]
public class EpJoinInvoice
{
    public int Id { get; set; }

    public string InvoiceCode { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public int? UploadId { get; set; }

    [DwNoJoin]
    public int? RestrictedUploadId { get; set; }

    [DwForceWhere(Operator.Equal, Value = "true")]
    public bool IsActive { get; set; } = true;
}

/// <summary>A payment upload row targeted by dynamic joins over the administrative surface.</summary>
[DwEntity(RequirePolicy = true)]
public class EpJoinUpload
{
    public int Id { get; set; }

    [DwAlias("batch_file")]
    public string FileName { get; set; } = string.Empty;

    [DwMask(MaskStrategy.Email)]
    [DwNoOrder]
    public string OperatorEmail { get; set; } = string.Empty;

    [DwNoSelect]
    public string InternalSecret { get; set; } = string.Empty;

    [DwNoJoin]
    public string SecretJoinCode { get; set; } = string.Empty;

    public string FundingCode { get; set; } = string.Empty;
}
