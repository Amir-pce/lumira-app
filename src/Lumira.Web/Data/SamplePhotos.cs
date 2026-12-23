namespace Lumira.Web.Data;

/// <summary>
/// Free photographs that fill a new site until the salon puts up its own (panel, «عکس‌ها»).
/// None of them shows this salon's work, so every one carries the photographer's name.
/// </summary>
public static class SamplePhotos
{
    private const string Commons = "https://commons.wikimedia.org/wiki/File:";

    public static List<Photo> For(IReadOnlyCollection<Service> services)
    {
        Photo P(PhotoPlace place, string file, int width, int height, string title, string? service, string credit, string page) => new()
        {
            Place = place, Src = "/img/sample/" + file, Ext = "webp", Width = width, Height = height, Title = title,
            ServiceId = service is null ? null : services.FirstOrDefault(s => s.Name.Contains(service))?.Id,
            Credit = credit, CreditUrl = Commons + page
        };
        List<Photo> photos =
        [
            P(PhotoPlace.Hero, "portrait", 1113, 1280, "زنی با موی روشن حالت‌دار و رژ زرشکی مات", null, "Omar Lopez, CC0", "Bold_Lipstick_(Unsplash).jpg"),
            P(PhotoPlace.Room, "treatment-room", 1800, 1140, "اتاقی آرام با نور گرم", null, "City of Amsterdam Defence Line, CC BY 2.0", "Fort_aan_de_Nekkerweg_IMG_2405_(11169256764).jpg"),
            P(PhotoPlace.Detail, "powder", 1500, 1000, "قلم روی پودر هلویی", null, "geehairimages, CC BY 2.0", "Eyeshadow_Application_on_Brush_-_50922296537.jpg"),
            P(PhotoPlace.Bride, "bride-garden", 1290, 1700, "عروس با موی نیمه‌باز و دسته‌گل", "عروس", "chuttersnap, CC0", "Bride_with_a_diverse_bouquet_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "makeup-artist", 1075, 1280, "سایه‌ی یاسی و خط چشم", "مجلسی", "freestocks.org, CC0", "Beauty_photoshoot_makeup_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "copper-hair", 1232, 1700, "رنگ مسی", "رنگ مو", "Hannah Morgan, CC0", "Hair_Freedom_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "braided-crown", 1286, 1277, "بافت تاجی", "عروس", "Pete Bellis, CC0", "French_Braid_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "nail-polish", 1500, 1188, "لاک زرشکی", "ناخن", "Kris Atomic, CC0", "Getting_her_nails_painted_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "red-lip", 921, 1217, "موی حالت‌دار و رژ قرمز", "مجلسی", "Alex Blăjan, CC0", "Woman_near_red_flower_bush_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "straight-hair", 1248, 1212, "براشینگ صاف", "براشینگ", "Pablo Charnas, CC0", "Need_A_Haircut_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "facial", 1500, 1368, "ماسک آبرسان", "فیشیال", "Sérgio Savarese, CC BY 2.0", "Facial_mask.jpg"),
            P(PhotoPlace.Gallery, "bride-braid", 1037, 1152, "بافت بلند عروس", "عروس", "Anne Edgar, CC0", "Bride_in_an_orchard_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "plum-hair", 1152, 1278, "رنگ آلویی", "رنگ مو", "Štefan Štefančík, CC0", "%C5%A0tefan_%C5%A0tefan%C4%8D%C3%ADk_2017-02-07_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "lip-brush", 1500, 1252, "میکاپ سبک روز", "مجلسی", "Alejandra Higareda, CC0", "Alejandra_Higareda_2017_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "loose-braid", 1190, 1277, "بافت ساده", "براشینگ", "Pete Bellis, CC0", "Braided_Hair_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "low-bun", 1152, 1280, "شینیون پایین", "براشینگ", "Tyler McRobert, CC0", "Woman_red_hair_looking_at_sky_(Unsplash).jpg"),
            P(PhotoPlace.Gallery, "scissors", 1500, 1000, "کوتاهی نوک مو", null, "geehairimages, CC BY 2.0", "Cutting_hair_-_haircuts.jpg")
        ];
        for (var i = 0; i < photos.Count; i++) photos[i].SortOrder = i + 1;
        return photos;
    }
}
