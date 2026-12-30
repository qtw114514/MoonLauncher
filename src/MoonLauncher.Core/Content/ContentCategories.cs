using System;
using System.Collections.Generic;
using MoonLauncher.Core.Localization;

namespace MoonLauncher.Core.Content
{
    public static class ContentCategories
    {
        public const string Optimization = "optimization";
        public const string Technology = "technology";
        public const string Magic = "magic";
        public const string Adventure = "adventure";
        public const string Decoration = "decoration";
        public const string Utility = "utility";
        public const string Storage = "storage";
        public const string Worldgen = "worldgen";
        public const string Mobs = "mobs";
        public const string Food = "food";
        public const string Library = "library";
        public const string Gameplay = "gameplay";
        public const string Vanilla = "vanilla";
        public const string Realistic = "realistic";
        public const string Cartoon = "cartoon";
        public const string Medieval = "medieval";
        public const string Steampunk = "steampunk";
        public const string Minimalist = "minimalist";
        public const string Audio = "audio";
        public const string Models = "models";
        public const string Gui = "gui";
        public const string HighPerformance = "high_performance";
        public const string LowPerformance = "low_performance";
        public const string Other = "other";
        public const string Creation = "creation";
        public const string Survival = "survival";
        public const string Puzzle = "puzzle";
        public const string Parkour = "parkour";
        public const string Minigame = "minigame";
        public const string GameMap = "game-map";

        private static readonly string[] ModCategories =
        {
            Optimization, Technology, Magic, Adventure, Decoration, Utility, Storage, Worldgen, Mobs, Food, Library,
        };

        private static readonly string[] PackCategories =
        {
            Adventure, Technology, Magic, Optimization, Decoration, Utility, Worldgen, Mobs, Food, Library,
        };

        private static readonly string[] ResourceCategories =
        {
            Vanilla, Realistic, Cartoon, Medieval, Steampunk, Minimalist, Audio, Models, Gui,
        };

        private static readonly string[] ShaderCategories =
        {
            Vanilla, Realistic, Cartoon, HighPerformance, LowPerformance, Optimization,
        };

        private static readonly string[] DataCategories =
        {
            Adventure, Worldgen, Mobs, Utility, Gameplay, Technology, Magic,
        };

        private static readonly string[] WorldCategories =
        {
            Adventure, Survival, Creation, GameMap, Puzzle, Parkour, Minigame,
        };

        public static IReadOnlyList<string> ForType(ContentProjectType type)
        {
            switch (type)
            {
                case ContentProjectType.Mod: return ModCategories;
                case ContentProjectType.Modpack: return PackCategories;
                case ContentProjectType.ResourcePack: return ResourceCategories;
                case ContentProjectType.Shader: return ShaderCategories;
                case ContentProjectType.World: return WorldCategories;
                default: return DataCategories;
            }
        }

        public static string NormalizeModrinth(string slug)
        {
            if (string.IsNullOrWhiteSpace(slug))
            {
                return null;
            }

            switch (slug.Trim().ToLowerInvariant())
            {
                case "vanilla-like": return Vanilla;
                case "game-mechanics":
                case "management": return Gameplay;
                case "high-performance": return HighPerformance;
                case "low-performance":
                case "potato": return LowPerformance;
                default:
                    string raw = slug.Trim();
                    return char.IsLower(raw[0]) || char.IsDigit(raw[0]) ? raw.ToLowerInvariant() : raw;
            }
        }

        public static string NormalizeCurseForge(string slug, int id)
        {
            if (id == 412) return Technology;
            if (id == 419) return Magic;
            if (id == 421) return Library;
            if (string.IsNullOrWhiteSpace(slug))
            {
                return null;
            }

            switch (slug.Trim().ToLowerInvariant())
            {
                case "vanilla-like": return Vanilla;
                case "world-generation":
                case "worldgen": return Worldgen;
                case "libraries":
                case "libraries-apis":
                case "library":
                case "api": return Library;
                case "food-farming": return Food;
                case "game-mechanics":
                case "management": return Gameplay;
                case "utility-qol":
                case "quality-of-life": return Utility;
                case "high-performance": return HighPerformance;
                case "low-performance":
                case "potato": return LowPerformance;
                default: return slug.Trim();
            }
        }

        public static string ToModrinthSlug(string category)
        {
            switch (category)
            {
                case Vanilla: return "vanilla-like";
                case Gameplay: return "game-mechanics";
                case HighPerformance: return "high-performance";
                case LowPerformance: return "low-performance";
                default: return category;
            }
        }

        public static string ToCurseForgeSlug(string category)
        {
            switch (category)
            {
                case Vanilla: return "vanilla-like";
                case Worldgen: return "world-generation";
                case Library: return "libraries-apis";
                case Gameplay: return "game-mechanics";
                case HighPerformance: return "high-performance";
                case LowPerformance: return "low-performance";
                default: return category;
            }
        }

        public static string DisplayName(string category)
        {
            if (string.IsNullOrEmpty(category))
            {
                return string.Empty;
            }

            switch (category)
            {
                case Optimization:
                case Technology:
                case Magic:
                case Adventure:
                case Decoration:
                case Utility:
                case Storage:
                case Worldgen:
                case Mobs:
                case Food:
                case Library:
                case Gameplay:
                case Vanilla:
                case Realistic:
                case Cartoon:
                case Medieval:
                case Steampunk:
                case Minimalist:
                case Audio:
                case Models:
                case Gui:
                case HighPerformance:
                case LowPerformance:
                case Other:
                case Creation:
                case Survival:
                case Puzzle:
                case Parkour:
                case Minigame:
                case GameMap:
                    return L.ContentUi.Category(category);
                default:
                    return category;
            }
        }

        public static void AddDistinct(List<string> target, string category)
        {
            if (target == null || string.IsNullOrEmpty(category))
            {
                return;
            }

            for (int i = 0; i < target.Count; i++)
            {
                if (string.Equals(target[i], category, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            target.Add(category);
        }
    }
}
