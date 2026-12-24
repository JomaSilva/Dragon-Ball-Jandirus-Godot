using System.Globalization;

namespace Jandirus.Core.Appearance;

// (2026-12-22, o pedido 481) AS FAMILIAS DE COR DOS CORPOS NOVOS. O PNG de cada corpo e cinza e guarda uma chave por tom. A tabela
// (PaletaCorpo481.Folhas.cs, gerada) diz de que familia e o tom, a luz dele dentro dela e a cor original, que e a de quem nao escolheu nada.
// O dono: "familias de cores em sprites onde regioes separadas compartilham a mesma opcao de cor". Luz 192 e a cor do seletor, como na roupa
// (PaletaRoupa470). A casa tem o mesmo sentido em todo corpo aberto (1 e sempre a calca), e por isso a escolha acompanha a troca de forma.
public static partial class PaletaCorpo481
{
    public const string Pasta = "res://Assets/Sprites/Generations/Corpos/";
    public const int Casas = 8;
    public const int Fixo = -1, Iris = -2, Sobrancelha = -3;

    /// <summary>
    /// Aberta: o jogador pinta toda familia. SoRoupa: Homem e Mulher, em que a pele continua a ser um dos tres tons. Fechada: a cor dela vem de
    /// outro lugar (as paletas do Bio, do Frost e do Janemba) ou de ninguem (os viloes).
    /// </summary>
    public enum Tintas { Aberta, SoRoupa, Fechada }

    public readonly record struct Tom481(byte Cinza, int Casa, byte Luz, Rgb Cor);

    /// <summary>Uma folha: o desenho (`Png`, sem pasta e sem extensao) mais a paleta. Dois corpos podem ter o mesmo desenho e outras cores.</summary>
    public sealed record Folha481(string Id, string Png, Tintas Modo, Tom481[] Tons, string?[] Familias)
    {
        /// <summary>(2026-12-23) As chaves dos pontos do corpo que passam por cima da roupa: a raiz do rabo do Bills, de costas.</summary>
        public byte[] Frente { get; init; } = [];
        public bool Tem(int casa) => (uint)casa < Casas && Familias[casa] != null;
        public bool Pinta(int casa) => Tem(casa) && (Modo == Tintas.Aberta || (Modo == Tintas.SoRoupa && casa != 0));

        /// <summary>A cor que o seletor mostra: o tom mais perto da luz 192.</summary>
        public Rgb Padrao(int casa)
        {
            Tom481 melhor = default;
            foreach (Tom481 t in Tons)
                if (t.Casa == casa && Math.Abs(t.Luz - 192) < Math.Abs(melhor.Luz - 192)) melhor = t;
            return melhor.Cor;
        }
    }

    private static readonly Dictionary<string, Folha481> PorId = new(StringComparer.Ordinal), PorCaminho = new(StringComparer.Ordinal);

    static PaletaCorpo481() => RegistrarTudo();

    /// <summary>Os corpos do jogo (o caminho de sempre, o da ficha e do save) que tem folha nova.</summary>
    public static IReadOnlyCollection<string> Caminhos => PorCaminho.Keys;
    public static IReadOnlyCollection<Folha481> Folhas => PorId.Values;

    public static Folha481? DoId(string? id) => id != null && PorId.TryGetValue(id, out var f) ? f : null;

    /// <summary>A folha deste corpo na idade pedida. Sem desenho jovem vale o adulto. Nulo = o corpo continua com a arte antiga.</summary>
    public static Folha481? Da(string? caminho, bool jovem = false)
    {
        if (caminho == null || !PorCaminho.TryGetValue(caminho, out var f)) return null;
        return jovem && PorId.TryGetValue("J" + f.Id[1..], out var j) ? j : f;
    }

    /// <summary>
    /// (2026-12-23) O canal "Olhos" da paleta do Bio-Androide nesta folha, ou -1 pra quem nao e uma das cinco formas dele. A paleta e as regioes
    /// sao as do pedido 448 (`Appearance.CorBio448`), e a ordem delas esta no `TelaDeCoresBio448`.
    /// </summary>
    public static int OlhosDoBio(string id) => id switch { "A139" => 6, "A140" => 5, "A141" or "A142" or "A143" => 7, _ => -1 };

    public static bool TemJovem(string? caminho) => Da(caminho, true) is { } f && f.Id[0] == 'J';

    /// <summary>
    /// (2026-12-23, o pedido 482) A FOLHA QUE SO EXISTE NO TAMANHO DE CRIANCA: o Makyo (31), o Spirit Doll (44), a Forma Pura do Majin (138) e os
    /// viloes de corpo jovem (300 a 399: o Cell Jr). O dono: *"makyo por so terem corpo de crianca eles sao sempre considerados small"*.
    /// </summary>
    public static bool SoDeCrianca(string? caminho) => Da(caminho) is { } f && CorpoBaixo(int.TryParse(f.Id.AsSpan(1), out int n) ? n : -1);

    /// <summary>O mesmo, pelo numero da folha.</summary>
    public static bool CorpoBaixo(int n) => n is 31 or 44 or 138 or (>= 300 and < 400);

    /// <summary>Alguma familia deste corpo aceita a cor do jogador?</summary>
    public static bool Pintavel(string? caminho) => Da(caminho) is { } f && Enumerable.Range(0, Casas).Any(f.Pinta);

    // "casa nome", "cinza luz cor, ...". Fixo, iris e sobrancelha nao tem luz: "cinza cor".
    private static void Registrar(string id, string png, string caminho, Tintas modo, params string[] familias)
    {
        var tons = new List<Tom481>();
        var nomes = new string?[Casas];
        byte[] frente = [];
        for (int i = 0; i < familias.Length; i += 2)
        {
            string nome = familias[i];
            if (nome == "frente") { frente = Array.ConvertAll(familias[i + 1].Split(", "), c => byte.Parse(c, CultureInfo.InvariantCulture)); continue; }
            int casa = nome switch { "fixo" => Fixo, "iris" => Iris, "sobrancelha" => Sobrancelha, _ => nome[0] - '0' };
            if (casa >= 0) nomes[casa] = nome[2..];
            foreach (string tom in familias[i + 1].Split(", "))
            {
                string[] p = tom.Split(' ');
                int rgb = int.Parse(p[^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                tons.Add(new Tom481(byte.Parse(p[0], CultureInfo.InvariantCulture), casa, casa < 0 ? (byte)0 : byte.Parse(p[1], CultureInfo.InvariantCulture),
                    new Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)));
            }
        }
        var folha = new Folha481(id, png, modo, [.. tons], nomes) { Frente = frente };
        PorId.Add(id, folha);
        if (caminho.Length > 0) PorCaminho.Add(caminho.StartsWith("res://", StringComparison.Ordinal) ? caminho : "res://Assets/Sprites/" + caminho, folha);
    }
}
