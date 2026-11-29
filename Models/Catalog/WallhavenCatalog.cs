using System.Collections.Generic;
using System.Linq;

namespace Wolpope.Models.Catalog
{
    /// <summary>
    /// Каталог стандартных категорий и тегов Wallhaven.cc.
    /// </summary>
    public static class WallhavenCatalog
    {
        public static List<TagItem> CreateDefaultTags() => new()
        {
            // 1. Anime & Manga
            new("Characters", "Anime & Manga"),
            new("Other", "Anime & Manga"),
            new("Series", "Anime & Manga"),
            new("Visual Novels", "Anime & Manga"),

            // 2. Art & Design
            new("Architecture", "Art & Design"),
            new("Digital", "Art & Design"),
            new("Photography", "Art & Design"),
            new("Traditional", "Art & Design"),

            // 3. Entertainment
            new("Comic Books & Graphic Novels", "Entertainment"),
            new("Events", "Entertainment"),
            new("Games", "Entertainment"),
            new("Literature", "Entertainment"),
            new("Movies", "Entertainment"),
            new("Music", "Entertainment"),
            new("Sports", "Entertainment"),
            new("Television", "Entertainment"),

            // 4. Knowledge
            new("History", "Knowledge"),
            new("Holidays", "Knowledge"),
            new("Military & Weapons", "Knowledge"),
            new("Quotes", "Knowledge"),
            new("Religion", "Knowledge"),
            new("Science", "Knowledge"),

            // 5. Location
            new("Cities", "Location"),
            new("Countries", "Location"),
            new("Other", "Location"),
            new("Space", "Location"),

            // 6. Miscellaneous
            new("Clothing", "Miscellaneous"),
            new("Colors", "Miscellaneous"),
            new("Companies & Logos", "Miscellaneous"),
            new("Food", "Miscellaneous"),
            new("Technology", "Miscellaneous"),

            // 7. Nature
            new("Animals", "Nature"),
            new("Landscapes", "Nature"),
            new("Plants", "Nature"),

            // 8. People
            new("Artists", "People"),
            new("Celebrities", "People"),
            new("Fictional Characters", "People"),
            new("Models", "People"),
            new("Musicians", "People"),
            new("Other Figures", "People"),
            new("Photographers", "People"),
            new("Pornstars", "People"),

            // 9. Vehicles
            new("Aircraft", "Vehicles"),
            new("Cars & Motorcycles", "Vehicles"),
            new("Ships", "Vehicles"),
            new("Spacecrafts", "Vehicles"),
            new("Trains", "Vehicles"),
        };

        public static List<string> GetCategories() =>
            CreateDefaultTags().Select(t => t.Category).Distinct().ToList();
    }
}
