namespace Jandirus.Core.Appearance;

// (2026-12-21, o pedido 480) Deixar na mesma ordem os cortes do jogo. A idade nao muda o nome salvo.
// (2026-12-22, o pedido 481) O caminho e o do PNG adulto. A tela troca a pasta conforme a cabeca: Jovem, ou Corpo antigo nas racas que
// conservam o desenho de antes. Os sete ultimos sao cortes do Generations que ainda nao tinham entrado na lista.
public static class Cortes480
{
    public const string Pasta = "res://Assets/Sprites/Generations/Cabelos/";
    private static readonly (string Nome, string Arquivo)[] Novos =
    [
        ("Android 18", "Android18"),
        ("Bulma Afro", "BulmaAfro"),
        ("Bulma Long", "BulmaLong"),
        ("Cumber", "Cumber"),
        ("Gogeta", "Gogeta"),
        ("Goten", "Goten"),
        ("Gotenks", "Gotenks"),
        ("Granola", "Granola"),
        ("Izuna", "Izuna"),
        ("Kefla", "Kefla"),
        ("Maximillia", "Maximillia"),
        ("Mrs. Brief", "MrsBrief"),
        ("Pig Tail", "PigTail"),
        ("Shallot", "Shallot"),
        ("Shop", "Shop"),
        ("Short", "Short"),
        ("Zancrus", "Zancrus"),
        ("Trunks", "Trunks"),
        ("Trunks Ponytail", "TrunksB"),
        ("Vegeta Jr", "VegetaJr"),
        ("Yamcha GT", "YamchaGT"),
        ("Yamcha Wild", "YamchaS"),
        ("Strange", "Strange"),
        ("Female Short", "Female1Adult"),
    ];

    /// <summary>Os PNG dos cortes novos, sem pasta e sem extensao.</summary>
    public static IEnumerable<string> Arquivos => Novos.Select(n => n.Arquivo);

    internal static void Acrescentar(VisualCatalog cat)
    {
        // (2026-12-22, o pedido 481) O corte de um habitante sai da semente dele e do TAMANHO da lista. Os sorteios param aqui, na lista de
        // antes: com os cortes novos dentro, quase todo mundo do mundo acordaria com outro cabelo.
        cat.CortesDoSorteio = cat.Cabelos.Count;
        foreach (var (nome, arquivo) in Novos)
            if (!cat.TemCabeloChamado(nome)) cat.Cabelos.Add((nome, Pasta + "Adulto/" + arquivo + ".png"));
    }
}
