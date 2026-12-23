using Lumira.Web.Data;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Lumira.Web.Site;

/// <summary>&lt;icon name="phone" /&gt;: one drawing from img/icons.svg, for the eye only.</summary>
[HtmlTargetElement("icon", TagStructure = TagStructure.WithoutEndTag)]
public class IconTagHelper(IFileVersionProvider files) : TagHelper
{
    public required string Name { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "svg";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "icon");
        output.Attributes.SetAttribute("aria-hidden", "true");
        output.Content.SetHtmlContent($"<use href=\"{files.AddFileVersionToPath("", "/img/icons.svg")}#{Name}\"/>");
    }

    // The salon names its services freely, so the drawing is found by a word in the name.
    private static readonly (string Word, string Icon)[] Words =
    [
        ("عروس", "bride"), ("مژه", "lash"), ("ابرو", "lash"), ("میکاپ", "makeup"), ("آرایش", "makeup"), ("ناخن", "nail"), ("مانیکور", "nail"),
        ("رنگ", "colour"), ("مش", "colour"), ("کوتاه", "scissors"), ("براشینگ", "dryer"), ("مو", "dryer"), ("پوست", "face"), ("فیشیال", "face")
    ];

    public static string For(Service service)
    {
        foreach (var text in new[] { service.Name, service.Category })
            foreach (var (word, icon) in Words)
                if (text.Contains(word)) return icon;
        return "sparkles";
    }
}
