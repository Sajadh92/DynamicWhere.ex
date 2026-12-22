using System.Globalization;
using System.Text;
using DynamicWhere.ex.Exceptions;
using DynamicWhere.ex.Policies.Config;
using DynamicWhere.ex.Policies.Context;
using DynamicWhere.ex.Policies.Enums;

namespace DynamicWhere.ex.Policies.Audit;

/// <summary>
/// Records a refused guarded query on the caller's audit buffer, when the posture audits refusals.
/// </summary>
/// <remarks>
/// Called from an exception filter at every guarded entry point, so a refusal raised anywhere beneath
/// one — the gate, resolution, a store, a transform — is written without each of those learning about
/// the audit. The refusal is never changed or swallowed. A buffer with no room left records nothing:
/// the query is being refused either way, and refusing it again for the audit would only replace the
/// reason the caller needed.
/// </remarks>
internal static class RefusalAudit
{
    /// <summary>The most characters of a field path an event records.</summary>
    private const int MaxRecordedPath = 256;

    internal static void Record(DwPolicyContext context, DwPolicyOptions options, Type entityType, PolicyException refusal)
    {
        if (!options.AuditRefusals || refusal.Audited)
        {
            return;
        }

        refusal.Audited = true;

        string path = Recordable(refusal.AuditPath ?? refusal.FieldPath);

        DwAuditEvent recorded = new(
            DateTimeOffset.UtcNow,
            entityType.FullName ?? entityType.Name,
            string.IsNullOrWhiteSpace(path) ? "*" : path,
            refusal.Feature,
            PolicyEffect.Deny,
            context.Subjects,
            context.Purpose,
            refusal.Tier,
            dryRun: false,
            refusal.ErrorCode);

        context.TryRecordAudit(recorded, options.Caps.MaxAuditEvents);
    }

    /// <summary>
    /// A path fit to store: cut to <see cref="MaxRecordedPath"/> characters, with every control, format,
    /// line separator and paragraph separator character escaped.
    /// </summary>
    /// <remarks>
    /// Under the strict tier a name that matches nothing is recorded as the caller sent it, so this is
    /// text a caller wrote. A line break in it would forge a second entry in any log written one event
    /// per line, and a name a megabyte long would be kept whole for as long as the audit is.
    /// </remarks>
    private static string Recordable(string? path) =>
        string.IsNullOrEmpty(path) ? string.Empty : Escaped(Cut(path!, MaxRecordedPath));

    /// <summary>
    /// Text a caller wrote, cut to <paramref name="length"/> characters and marked as cut.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="length">The most characters of it to keep.</param>
    /// <returns><paramref name="text"/> itself when it is no longer than that.</returns>
    internal static string Cut(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        // Never between the two halves of a surrogate pair, which would store half a character.
        int kept = char.IsHighSurrogate(text[length - 1]) ? length - 1 : length;

        return text.Substring(0, kept) + "…";
    }

    /// <summary>
    /// Text a caller wrote, with every control, format, line separator and paragraph separator character
    /// escaped, for an answer or a record that names it.
    /// </summary>
    /// <param name="text">The text, which may be null.</param>
    /// <returns><paramref name="text"/> itself when it holds no such character.</returns>
    internal static string Escaped(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        string cut = text!;
        StringBuilder? escaped = null;

        for (int i = 0; i < cut.Length; i += char.IsSurrogatePair(cut, i) ? 2 : 1)
        {
            int units = char.IsSurrogatePair(cut, i) ? 2 : 1;

            if (!Hidden(CharUnicodeInfo.GetUnicodeCategory(cut, i)))
            {
                escaped?.Append(cut, i, units);

                continue;
            }

            escaped ??= new StringBuilder(cut.Length + 16).Append(cut, 0, i);

            for (int unit = i; unit < i + units; unit++)
            {
                escaped.Append("\\u").Append(((int)cut[unit]).ToString("x4", CultureInfo.InvariantCulture));
            }
        }

        return escaped?.ToString() ?? cut;
    }

    /// <summary>
    /// True for a character that breaks a line or shows nothing where it stands.
    /// </summary>
    /// <remarks>
    /// Control characters include the line feed and carriage return, but a log viewer also breaks a line
    /// at U+2028 and U+2029, and a format character such as U+202E reverses the text after it without
    /// showing itself. Any of them in a name the caller wrote would make the record read as something
    /// other than what was sent. A character outside the Basic Multilingual Plane is judged whole, so a
    /// format character written as a surrogate pair is escaped too.
    /// </remarks>
    private static bool Hidden(UnicodeCategory category) =>
        category is UnicodeCategory.Control
            or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator

            // Half of a pair with no other half: not text at all, and a store that writes UTF-8 refuses it.
            or UnicodeCategory.Surrogate;
}
