using Lumira.Web.Data;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Lumira.Web.Site;

/// <summary>&lt;picture-of photo="x" sizes="50vw" eager="true" /&gt;: one photo, in the size the screen needs.</summary>
[HtmlTargetElement("picture-of", TagStructure = TagStructure.WithoutEndTag)]
public class PictureTagHelper : TagHelper
{
    public required Photo Photo { get; set; }
    public string Sizes { get; set; } = "50vw";
    public bool Eager { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        // The small file fits inside 720 by 900; see js/admin.js, which makes it.
        var scale = Math.Min(1, Math.Min(720.0 / Photo.Width, 900.0 / Photo.Height));
        output.TagName = "img";
        output.TagMode = TagMode.StartTagOnly;
        output.Attributes.SetAttribute("src", Photo.Small);
        output.Attributes.SetAttribute("srcset", $"{Photo.Small} {Math.Round(Photo.Width * scale)}w, {Photo.Large} {Photo.Width}w");
        output.Attributes.SetAttribute("sizes", Sizes);
        output.Attributes.SetAttribute("width", Photo.Width);
        output.Attributes.SetAttribute("height", Photo.Height);
        output.Attributes.SetAttribute("alt", Photo.Title);
        output.Attributes.SetAttribute("decoding", "async");
        if (Eager) output.Attributes.SetAttribute("fetchpriority", "high");
        else output.Attributes.SetAttribute("loading", "lazy");
    }
}
