namespace GraceKey;

/// <summary>The answer to "may this customer use the app now?"</summary>
public enum LicenseStatus
{
    /// <summary>There is no usable license. See <see cref="CheckResult.Reason"/>.</summary>
    Invalid,

    /// <summary>The trial or paid time is running.</summary>
    Active,

    /// <summary>Paid time is over, but the extra days are running.</summary>
    Grace,

    /// <summary>Time is over.</summary>
    Ended,

    /// <summary>The device clock was moved back by more than a day.</summary>
    ClockChanged,
}

/// <summary>Why a license is invalid.</summary>
public enum InvalidReason
{
    /// <summary>The license is not invalid.</summary>
    None,

    /// <summary>There is no license yet.</summary>
    Missing,

    /// <summary>The text is not a license, or part of it is missing.</summary>
    Malformed,

    /// <summary>It was changed, or signed with another key.</summary>
    BadSignature,

    /// <summary>It is for another app.</summary>
    WrongApp,

    /// <summary>It is for another device.</summary>
    WrongDevice,
}

/// <summary>The result of a license check.</summary>
public sealed class CheckResult
{
    internal CheckResult(LicenseStatus status, License license, int daysLeft = 0)
    {
        Status = status;
        License = license;
        DaysLeft = daysLeft;
    }

    internal CheckResult(InvalidReason reason) => Reason = reason;

    /// <summary>Where the customer stands.</summary>
    public LicenseStatus Status { get; }

    /// <summary>True when the customer may add, edit and delete. Viewing and exporting should always work.</summary>
    public bool CanEdit => Status is LicenseStatus.Active or LicenseStatus.Grace;

    /// <summary>
    /// Full days left after today, so it is 0 on the last day.
    /// It counts to the end date when active, and to read-only when in grace.
    /// </summary>
    public int DaysLeft { get; }

    /// <summary>What is inside the license. Null when the status is <see cref="LicenseStatus.Invalid"/>.</summary>
    public License? License { get; }

    /// <summary>Why the license is invalid.</summary>
    public InvalidReason Reason { get; }
}
