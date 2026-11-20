using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>An address Plesk lists for the server a subscription can be hosted on.</summary>
/// <param name="Address">The address as Plesk writes it, IPv4 or IPv6.</param>
/// <param name="Type">Whether the address is shared or exclusive.</param>
public sealed record PleskAddress(string Address, PleskAddressType Type);
