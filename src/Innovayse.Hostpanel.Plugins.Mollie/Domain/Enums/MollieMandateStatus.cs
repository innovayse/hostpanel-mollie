namespace Innovayse.Hostpanel.Plugins.Mollie.Domain.Enums;

/// <summary>
/// The status of a Mollie mandate as the Mandates API reports it (<c>valid</c>, <c>pending</c>, <c>invalid</c>). Read
/// with
/// <see cref="MollieWire.Parse{TEnum}"/>. Values start at 1.
/// </summary>
internal enum MollieMandateStatus
{
    /// <summary>A status this plugin does not know; treated as not usable.</summary>
    Unknown = 1,

    /// <summary>The mandate is valid and can be charged.</summary>
    Valid = 2,

    /// <summary>The mandate was created and is not valid yet; it cannot be charged.</summary>
    Pending = 3,

    /// <summary>The mandate is no longer valid, for example because it was revoked; it cannot be charged.</summary>
    Invalid = 4,
}
