namespace Dega.Team.WebApp.Data;

public static class MovementTypeCatalog
{
    public static IReadOnlyList<string> Options { get; } =
    [
        "Студсовет",
        "Клуб и сообщество",
        "Сборная",
        "Студенческий отряд",
        "Другое"
    ];
}
