using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using TURZX.StarCitizen.Localization;

namespace TURZX.StarCitizen.Web;

/// <summary>Texts of the web pages from the language files (ASCT Web and, linked, ASCT Web_IN).</summary>
internal static partial class PageText
{
    /// <summary>
    /// The pages and the script carry {{t:key}} for every text and {{lang}} for the language code; filled in when sent,
    /// so a language change (key G) shows on the next reload. HTML gets HTML-encoded texts, JavaScript JSON-escaped ones.
    /// </summary>
    internal static byte[] Translate(string name, byte[] body)
    {
        bool js = name.EndsWith(".js", StringComparison.Ordinal);
        if (!js && !name.EndsWith(".html", StringComparison.Ordinal)) return body;
        string text = TextKey().Replace(Encoding.UTF8.GetString(body), m =>
        {
            string value = Localizer.T(m.Groups[1].Value);
            return js ? System.Text.Json.JsonSerializer.Serialize(value)[1..^1] : WebUtility.HtmlEncode(value);
        }).Replace("{{lang}}", Localizer.Language);
        return Encoding.UTF8.GetBytes(text);
    }

    [GeneratedRegex(@"\{\{t:([a-z0-9_.]+)\}\}")]
    private static partial Regex TextKey();
}
