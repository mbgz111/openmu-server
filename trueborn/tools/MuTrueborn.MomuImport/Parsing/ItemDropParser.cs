namespace MuTrueborn.MomuImport.Parsing;

using System.Xml.Linq;

/// <summary>Reads the explicit drop rules of <c>Data\Item\ItemDrop.xml</c>.</summary>
internal static class ItemDropParser
{
    /// <summary>Reads all <c>RuleDrop</c> elements with their items.</summary>
    public static List<DropRule> Parse(XDocument document)
    {
        var result = new List<DropRule>();
        foreach (var ruleElement in document.Descendants("RuleDrop"))
        {
            var rule = new DropRule();
            foreach (var attribute in ruleElement.Attributes())
            {
                rule.Values[attribute.Name.LocalName] = attribute.Value;
            }

            foreach (var item in ruleElement.Elements("Item"))
            {
                rule.Items.Add(item.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value, StringComparer.OrdinalIgnoreCase));
            }

            result.Add(rule);
        }

        return result;
    }
}
