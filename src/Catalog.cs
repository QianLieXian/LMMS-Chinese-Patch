using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

internal sealed class CatalogEntry
{
    internal readonly string Context;
    internal readonly XElement Message;

    internal CatalogEntry(string context, XElement message)
    {
        Context = context;
        Message = message;
    }

    internal string Source { get { return (string)Message.Element("source") ?? ""; } }
    internal bool IsPlural { get { return (string)Message.Attribute("numerus") == "yes"; } }

    internal Tuple<string, string, string, bool> Key
    {
        get { return Tuple.Create(Context, Source, (string)Message.Element("comment") ?? "", IsPlural); }
    }

    internal bool IsFinished
    {
        get
        {
            XElement target = Message.Element("translation");
            if (target == null || target.Attribute("type") != null)
                return false;
            if (!IsPlural)
                return !String.IsNullOrWhiteSpace(target.Value);
            return target.Elements("numerusform").Any() &&
                target.Elements("numerusform").All(form => !String.IsNullOrWhiteSpace(form.Value));
        }
    }
}

internal sealed class Catalog
{
    private static readonly Regex Placeholder = new Regex(@"%L?(?:[1-9]\d*|n)", RegexOptions.CultureInvariant);
    private static readonly Regex FileFilter = new Regex(@"\*\.[A-Za-z0-9]+", RegexOptions.CultureInvariant);
    private readonly Dictionary<Tuple<string, string, string, bool>, CatalogEntry> entries;

    private Catalog(IEnumerable<CatalogEntry> entries)
    {
        this.entries = new Dictionary<Tuple<string, string, string, bool>, CatalogEntry>();
        foreach (CatalogEntry entry in entries)
        {
            if (this.entries.ContainsKey(entry.Key))
                throw new InvalidDataException("词条重复：" + entry.Context + " / " + entry.Source);
            this.entries.Add(entry.Key, entry);
        }
    }

    internal IEnumerable<CatalogEntry> Entries { get { return entries.Values; } }
    internal int Count { get { return entries.Count; } }
    internal bool Contains(CatalogEntry entry) { return entries.ContainsKey(entry.Key); }

    internal static Catalog Load(string path)
    {
        XElement root = ReadXml(path).Root;
        if (root == null || root.Name != "TS")
            throw new InvalidDataException("不是有效的 Qt TS 文件：" + Path.GetFileName(path));

        return new Catalog(
            from context in root.Elements("context")
            let name = (string)context.Element("name")
            where !String.IsNullOrEmpty(name)
            from message in context.Elements("message")
            let target = message.Element("translation")
            let state = target == null ? null : (string)target.Attribute("type")
            where state != "obsolete" && state != "vanished"
                && !String.IsNullOrWhiteSpace((string)message.Element("source"))
            select new CatalogEntry(name, message));
    }

    internal static XDocument ReadXml(string path)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Parse,
            XmlResolver = null,
            MaxCharactersFromEntities = 2048,
            MaxCharactersInDocument = 12000000
        };
        using (XmlReader reader = XmlReader.Create(path, settings))
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

    internal Catalog WithCustomTranslations(Catalog custom)
    {
        var merged = new Dictionary<Tuple<string, string, string, bool>, CatalogEntry>(entries);
        foreach (CatalogEntry entry in custom.Entries.Where(entry => entry.IsFinished))
        {
            XElement translation = entry.Message.Element("translation");
            string[] forms = entry.IsPlural
                ? translation.Elements("numerusform").Select(element => element.Value).ToArray()
                : new[] { translation.Value };
            if (forms.Length != 1 || forms.Any(value =>
                !SameTokens(Placeholder, entry.Source, value) || !SameTokens(FileFilter, entry.Source, value)))
            {
                throw new InvalidDataException("自定义译文的占位符、文件扩展名或复数格式不匹配。\n" +
                    entry.Context + "\n" + entry.Source);
            }
            merged[entry.Key] = entry;
        }
        return new Catalog(merged.Values);
    }

    internal bool HasTranslation(CatalogEntry entry)
    {
        CatalogEntry match;
        return entries.TryGetValue(entry.Key, out match) && match.IsFinished;
    }

    internal static void Write(string path, IEnumerable<CatalogEntry> entries, bool unfinished)
    {
        var root = new XElement("TS", new XAttribute("version", "2.1"),
            new XAttribute("language", "zh_CN"), new XAttribute("sourcelanguage", "en"));
        foreach (var group in entries.GroupBy(entry => entry.Context).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var context = new XElement("context", new XElement("name", group.Key));
            foreach (CatalogEntry entry in group.OrderBy(entry => entry.Source, StringComparer.Ordinal))
            {
                var message = new XElement(entry.Message);
                if (unfinished)
                {
                    message.Elements("translation").Remove();
                    var target = new XElement("translation", new XAttribute("type", "unfinished"));
                    if (entry.IsPlural)
                        target.Add(new XElement("numerusform"));
                    message.Add(target);
                }
                context.Add(message);
            }
            root.Add(context);
        }
        new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XDocumentType("TS", null, null, null), root).Save(path);
    }

    private static bool SameTokens(Regex pattern, string source, string translation)
    {
        Func<string, IEnumerable<string>> tokens = text =>
            pattern.Matches(text).Cast<Match>().Select(match => match.Value).OrderBy(value => value, StringComparer.Ordinal);
        return tokens(source).SequenceEqual(tokens(translation), StringComparer.Ordinal);
    }
}

internal sealed class Audit
{
    internal readonly int Total;
    internal readonly int New;
    internal readonly int NewMissing;
    internal readonly CatalogEntry[] Missing;

    internal Audit(Catalog current, Catalog baseline, Catalog translations)
    {
        Total = current.Count;
        Missing = current.Entries.Where(entry => !translations.HasTranslation(entry)).ToArray();
        New = current.Entries.Count(entry => !baseline.Contains(entry));
        NewMissing = Missing.Count(entry => !baseline.Contains(entry));
    }

    internal string Summary
    {
        get
        {
            return String.Format(CultureInfo.InvariantCulture,
                "当前可翻译词条　{0}\n已覆盖　{1}\n未汉化　{2}\n相对基准版新增　{3}（其中未汉化　{4}）",
                Total, Total - Missing.Length, Missing.Length, New, NewMissing);
        }
    }
}
