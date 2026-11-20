using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Innovayse.Hostpanel.Plugins.Plesk.Infrastructure;

/// <summary>Builds Plesk XML API request packets and reads their replies.</summary>
/// <remarks>
/// Every request carries one operation. A reply carries one <c>result</c> for each object the operation selected: one for
/// an operation on one object, several for a read of every subscription of an owner or of the server. The status is read
/// from each result's own <c>status</c> child only: a customer's or a subscription's <c>gen_info</c> holds a numeric
/// <c>status</c> of its own, and reading the first one found in the document would mistake "0" for the call's outcome.
/// A refusal the API raises before it reads the operation (a wrong key, HTTP instead of HTTPS) comes back under
/// <c>system</c> instead.
/// </remarks>
internal static class PleskPacket
{
    /// <summary>The status text Plesk answers a successful operation with.</summary>
    private const string OkStatus = "ok";

    /// <summary>Wraps one operation in a request packet.</summary>
    /// <param name="operation">The operation, e.g.
    /// <c>&lt;customer&gt;&lt;get&gt;...&lt;/get&gt;&lt;/customer&gt;</c>.</param>
    /// <returns>The request body.</returns>
    public static string Build(XElement operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return new XElement("packet", operation).ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Reads the reply to a one-operation packet.</summary>
    /// <param name="body">The response body.</param>
    /// <returns>
    /// Success with the <c>result</c> element, or a refusal with Plesk's error code; null when the body is not a reply
    /// Plesk would send.
    /// </returns>
    public static PleskReply? Parse(string body)
    {
        XElement root;
        try
        {
            // A reply never holds a DTD, so one is refused instead of being expanded or fetched.
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = XmlReader.Create(new StringReader(body), settings);
            root = XElement.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }

        if (root.Name != "packet")
        {
            return null;
        }

        if (root.Element("system") is { } system)
        {
            return ReadOutcome(system);
        }

        var results = root.Descendants("result").ToList();
        if (results.Count == 0)
        {
            return null;
        }

        // One failed result fails the reply, so a listing read in part is never taken for the whole.
        foreach (var result in results)
        {
            var reply = ReadOutcome(result);
            if (reply is null || !reply.IsSuccess)
            {
                return reply;
            }
        }

        return new PleskReply(true, null, results);
    }

    /// <summary>Reads the status of one outcome element.</summary>
    /// <param name="outcome">A <c>result</c> or <c>system</c> element.</param>
    /// <returns>
    /// Success carrying the element, a refusal with Plesk's error code, or null when the element states neither.
    /// </returns>
    private static PleskReply? ReadOutcome(XElement outcome)
    {
        if (outcome.Element("status")?.Value is not { } status)
        {
            return null;
        }

        if (string.Equals(status, OkStatus, StringComparison.OrdinalIgnoreCase))
        {
            return new PleskReply(true, null, [outcome]);
        }

        return int.TryParse(outcome.Element("errcode")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture,
            out var code)
            ? new PleskReply(false, code, [])
            : null;
    }
}
