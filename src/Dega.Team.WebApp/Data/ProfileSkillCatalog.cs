using System.Text.Json;

namespace Dega.Team.WebApp.Data;

public sealed record ProfileSkillCategory(string Title, IReadOnlyList<string> Skills);

public static class ProfileSkillCatalog
{
    public const int MaxSkills = 10;

    public static IReadOnlyList<ProfileSkillCategory> Categories { get; } =
    [
        new("Что умею руками",
        [
            "Готовлю вкусную еду",
            "Пеку выпечку",
            "Завариваю хороший кофе/чай",
            "Делаю макияж",
            "Шью/вяжу/рукодельничаю",
            "Рисую",
            "Фотографирую",
            "Монтирую видео",
            "Создаю оформление (Figma/Photoshop)",
            "Чиню мелкие бытовые вещи"
        ]),
        new("Цифра и техника",
        [
            "Разбираюсь в компьютерах/телефонах",
            "Умею программировать",
            "Работаю в Excel/таблицах",
            "Делаю презентации",
            "Разбираюсь в социальных сетях и публикациях",
            "Могу настроить страницу или приложение",
            "Разбираюсь в играх и киберспорте",
            "Работаю с ИИ-инструментами",
            "Могу помочь с техникой друзьям",
            "Разбираюсь в автомобилях"
        ]),
        new("Дом и быт",
        [
            "Готовлю",
            "Убираю и организую пространство",
            "Ухаживаю за растениями",
            "Ухаживаю за животными",
            "Планирую бюджет",
            "Организую переезд/сборы",
            "Собираю мебель",
            "Слежу за порядком",
            "Могу приготовить что-то на компанию",
            "Забочусь о близких"
        ]),
        new("Общение и люди",
        [
            "Умею слушать",
            "Поддерживаю в трудную минуту",
            "Организую встречи и движ",
            "Умею выступать на публике",
            "Договариваюсь и решаю конфликты",
            "Работаю в команде",
            "Могу развеселить",
            "Умею вести переписку и не теряться",
            "Говорю на иностранном языке"
        ]),
        new("Досуг и движ",
        [
            "Организую поездки",
            "Вожу машину",
            "Готовлюсь к походам",
            "Играю в настолки",
            "Разбираюсь в кино/сериалах",
            "Разбираюсь в музыке",
            "Занимаюсь спортом",
            "Танцую",
            "Пою/играю на музыкальном инструменте",
            "Могу научить чему-то новому"
        ])
    ];

    private static readonly Dictionary<string, string[]> CategoryEmojis = new(StringComparer.Ordinal)
    {
        ["Что умею руками"] = ["🍳", "🥐", "☕", "💄", "🧶", "🎨", "📸", "🎬", "🖌️", "🔧"],
        ["Цифра и техника"] = ["💻", "⌨️", "📊", "📽️", "📱", "🌐", "🎮", "🤖", "🛠️", "🚗"],
        ["Дом и быт"] = ["🍲", "🧹", "🪴", "🐾", "💰", "📦", "🪑", "🧺", "🍽️", "❤️"],
        ["Общение и люди"] = ["👂", "🤝", "🎉", "🎤", "🕊️", "🧑‍🤝‍🧑", "😄", "💬", "🌍"],
        ["Досуг и движ"] = ["🗺️", "🚘", "🥾", "🎲", "🎞️", "🎵", "⚽", "💃", "🎸", "🧠"]
    };

    private static readonly HashSet<string> CatalogSkills = Categories
        .SelectMany(category => category.Skills)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> LegacySkillAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Делаю дизайн (Figma/Photoshop)"] = "Создаю оформление (Figma/Photoshop)",
        ["Разбираюсь в соцсетях и контенте"] = "Разбираюсь в социальных сетях и публикациях",
        ["Могу настроить сайт/приложение"] = "Могу настроить страницу или приложение"
    };

    private static readonly HashSet<string> RemovedLegacySkills = new(StringComparer.OrdinalIgnoreCase)
    {
        "Легко знакомлюсь"
    };

    public static string GetEmoji(string categoryTitle, int skillIndex) =>
        CategoryEmojis.TryGetValue(categoryTitle, out var emojis) &&
        skillIndex >= 0 && skillIndex < emojis.Length
            ? emojis[skillIndex]
            : "✨";

    public static string GetEmoji(string skill)
    {
        foreach (var category in Categories)
        {
            for (var index = 0; index < category.Skills.Count; index++)
            {
                if (category.Skills[index].Equals(skill, StringComparison.OrdinalIgnoreCase))
                    return GetEmoji(category.Title, index);
            }
        }

        return "✨";
    }

    public static string[] Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return [];

        try
        {
            var parsed = JsonSerializer.Deserialize<string[]>(raw);
            if (parsed is not null)
                return Normalize(parsed);
        }
        catch (JsonException)
        {
        }

        var legacy = raw.Trim().Trim('[', ']').Replace("\"", "");
        return Normalize(legacy.Split(',', StringSplitOptions.RemoveEmptyEntries));
    }

    public static bool IsCatalogSkill(string skill) => CatalogSkills.Contains(skill);

    public static string Serialize(IEnumerable<string> skills)
    {
        var normalized = Normalize(skills);
        if (normalized.Length > MaxSkills)
            throw new ArgumentOutOfRangeException(nameof(skills), $"Не больше {MaxSkills} навыков.");

        return JsonSerializer.Serialize(normalized);
    }

    private static string[] Normalize(IEnumerable<string> skills) =>
        skills.Select(NormalizeSkill)
            .Where(skill => skill.Length > 0 && !RemovedLegacySkills.Contains(skill))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static string NormalizeSkill(string skill)
    {
        var trimmed = skill.Trim();
        return LegacySkillAliases.TryGetValue(trimmed, out var replacement) ? replacement : trimmed;
    }
}
