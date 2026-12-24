using Godot;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// O BONECO DE DANO -- o `damage_indct` do BYOND, no canto superior direito.
///
/// Um corpo montado por CAMADAS, uma por regiao, e cada camada tingida pela vida DAQUELE
/// membro. E a unica leitura honesta de um corpo por partes: uma barra de vida unica esconde
/// justamente o que importa (o torso a 15% e o braco a 100% dao a mesma "media" que os dois
/// a 57%, e so um dos dois casos e um nocaute a um golpe de distancia).
///
/// (2026-12-18, o pedido 437) Cada camada e a mascara do membro na base escolhida. A aba Corpo amplia o mesmo painel.
/// </summary>
public partial class BodyDoll : Control
{
    public const int Escala = 1;

    /// <summary>
    /// Verde -> lima -> amarelo -> laranja -> vermelho -> vinho. As mesmas seis faixas e as
    /// mesmas seis cores do original, pra quem jogou o BYOND ler a mesma coisa.
    /// </summary>
    public static Color Cor(double pct) => pct switch
    {
        >= 100 => new Color("22ee22"),
        >= 80 => new Color("9bff00"),
        >= 60 => new Color("ffe400"),
        >= 40 => new Color("ff8a00"),
        >= 20 => new Color("ff2200"),
        _ => new Color("7a0000"),
    };

    /// <summary>Membro ARRANCADO le roxo -- nao "vermelho bem escuro", que se confunde com ferido.</summary>
    public static readonly Color CorDecepado = new("9b30ff");

    // (2026-12-18, o pedido 437) O desenho olha para o jogador. A direita anatomica esta na esquerda da tela.
    private static readonly string[][] Partes =
    [
        ["Cabeca"], ["Torso"], ["Abdomen"], ["Reprodutor"],
        ["Braco direito", "Mao direita"], ["Braco esquerdo", "Mao esquerda"],
        ["Perna direita", "Pe direito"], ["Perna esquerda", "Pe esquerdo"], ["Rabo"],
    ];

    private readonly Color[] _cores = new Color[Partes.Length];
    private readonly LeitorDeSilhueta _leitor = new(ferimentos: true);
    private Silhueta _corpo;
    internal bool CaudaNaTelaDeTeste => _corpo.Conhecida && _corpo.Rabo;

    public override void _Ready()
    {
        Size = CustomMinimumSize = Silhueta.Tamanho;
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
        Array.Fill(_cores, Cor(100));
        if (GameClient.Instance is { } cli)
        {
            cli.CorpoAtualizado += Mostrar;
            Mostrar(cli.Corpo);
        }
    }

    public override void _ExitTree()
    {
        if (GameClient.Instance is { } cli) cli.CorpoAtualizado -= Mostrar;
    }

    public override void _Process(double delta) => AtualizarBase();

    private void AtualizarBase()
    {
        if (GameClient.Instance is not { } cli) return;
        // A aparencia pode mudar sem chegar dano, como na evolucao permanente.
        var atual = _leitor.Ler(cli.LocalId, proprio: true);
        if (atual == _corpo) return;
        _corpo = atual;
        QueueRedraw();
    }

    public override void _Draw() => _corpo.Desenhar(this, _cores);

    private void Mostrar(List<Protocol.ParteState> corpo)
    {
        var mapa = new Dictionary<string, Protocol.ParteState>(corpo.Count);
        foreach (Protocol.ParteState p in corpo) mapa[p.Nome] = p;
        for (int i = 0; i < Partes.Length; i++)
        {
            (bool tem, double media, bool perdido) = Regiao(mapa, Partes[i]);
            _cores[i] = perdido ? CorDecepado : Cor(tem ? media : 100);
        }

        // (2026-12-18, o pedido 438) Trocar a mascara no mesmo quadro da cor, sem aviso de texto por cima dos pes.
        AtualizarBase();
        QueueRedraw();
    }

    /// <summary>
    /// A cor de uma REGIAO do desenho, a partir das partes que ela resume.
    ///
    /// ROXO SO PELO MEMBRO INTEIRO: perder so a MAO nao pinta o braco de roxo -- ela entra na
    /// media como zero, e o braco fica laranja. Roxo e reservado pra "esta regiao nao existe
    /// mais", que e o primeiro nome da lista (o membro-pai).
    /// </summary>
    private static (bool Tem, double Media, bool Perdido) Regiao(
        Dictionary<string, Protocol.ParteState> mapa, string[] partes)
    {
        double soma = 0;
        int n = 0;
        bool perdido = false;

        for (int i = 0; i < partes.Length; i++)
        {
            if (!mapa.TryGetValue(partes[i], out Protocol.ParteState p)) continue;
            soma += p.Decepado ? 0 : p.Vida;   // decepado CONTA como zero, nao sai da conta
            n++;
            if (i == 0 && p.Decepado) perdido = true;
        }

        return n == 0 ? (false, 0, false) : (true, soma / n, perdido);
    }
}

// (2026-12-18, o pedido 437) A referencia so dura enquanto o mesmo corpo esta na arvore.
// Cada painel tem seu leitor. Um alvo oculto nao mostra a raca nem se perdeu a cauda.
internal sealed class LeitorDeSilhueta(bool ferimentos = false)
{
    private int _id;
    private CharacterVisual? _visual;
    private string _base = "";
    private Silhueta _ultima;
    private List<Protocol.ParteState>? _partes;
    private bool _raboLocal;

    internal Silhueta Ler(int id, bool proprio)
    {
        if (id == 0 || World.Instancia is not { } mundo) return default;
        if (id != _id || _visual == null || !GodotObject.IsInstanceValid(_visual) || !_visual.IsInsideTree())
        {
            _id = id;
            _visual = mundo.VisualDe(id);
        }
        if (_visual == null || (!proprio && !_visual.IsVisibleInTree())) return default;
        var (folha, saiyajin, cauda) = _visual.BaseDoPainel;
        // Cada pacote de membros traz uma lista nova. A mira sem alvo e o painel de dano leem a mesma lista.
        if (proprio && GameClient.Instance?.Corpo is { Count: > 0 } partes)
        {
            if (!ReferenceEquals(_partes, partes))
            {
                _partes = partes;
                // (2026-12-18, o pedido 438) A cauda que regenera fica roxa no dano. So uma cauda presente recebe mira.
                _raboLocal = partes.Exists(p => p.Nome == "Rabo" && (ferimentos ? !p.Perdido : !p.Decepado));
            }
            cauda = _raboLocal;
        }
        cauda &= saiyajin;
        if (_base != folha || _ultima.Rabo != cauda)
        {
            _base = folha;
            _ultima = Silhueta.DaFolha(folha, cauda);
        }
        return _ultima;
    }
}

// (Ensaio 480) Cada base tem oito membros e uma cauda recortada atras deles. As duas molduras fecham o atlas.
// O indice e da folha base. Roupa, cabelo e forma temporaria nao mudam a anatomia.
internal readonly record struct Silhueta(int Numero, bool Rabo)
{
    internal const string Arte = "res://Assets/Sprites/Misc/HUD/Silhuetas437.png";
    internal static readonly Vector2 Tamanho = new(96, 96);
    private static readonly Rect2 Quadro = new(Vector2.Zero, Tamanho);
    private static int Fundo => Indices.Count * 9;
    private const string Padrao = "res://Assets/Sprites/Character Icons/NewPaleMale.tres";
    private static readonly Dictionary<string, int> Indices = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>(
        Godot.FileAccess.GetFileAsString("res://Assets/Data/silhuetas437.json"))!;
    private static readonly Texture2D Folha = GD.Load<Texture2D>(Arte);

    // (2026-12-20, o pedido 468) A tinta dos membros e o clique continuam na grade de 32. Os tracos usam os 96 pixels do painel.
    // Vinte e duas colunas na ordem de silhuetas437.json. A segunda metade inclui os contornos da cauda.
    private static readonly Texture2D Detalhes = GD.Load<Texture2D>("res://Assets/Sprites/Misc/HUD/Detalhes468.png");
    private Rect2 Tracos()
    {
        int baseDoCorpo = Numero - 1;
        int indice = baseDoCorpo + (Rabo ? Indices.Count : 0);
        return new Rect2(new Vector2(indice % 22, indice / 22) * Tamanho, Tamanho);
    }
    private static Image? _pixels;

    internal bool Conhecida => Numero != 0;

    // (2026-12-22, o pedido 481) O vilao de folha propria usa a silhueta de quem tem o mesmo corpo: a forma do Frost, a mulher, o corpo jovem.
    private const string Icones = "res://Assets/Sprites/Character Icons/";
    private static string Parecido(string caminho) => caminho.GetFile().GetBaseName() switch
    {
        "Freeza forma 1" => Icones + "Frost Demons/Changling - Form 1.tres",
        "Freeza forma 2" => Icones + "Frost Demons/Changling - Form 2.tres",
        "Freeza forma 3" => Icones + "Frost Demons/Changling - Form 3.tres",
        "Freeza forma final" => Icones + "Frost Demons/Changeling Form 4.tres",
        "Mecha Freeza" => Icones + "Frost Demons/Mecha Frieza.tres",
        "Android 18 Base" => Icones + "NewPaleFemale.tres",
        "Alien, Guldo" or "Cell Jr" => "J41",
        _ => caminho
    };

    internal static Silhueta DaFolha(string caminho, bool rabo)
    {
        if (caminho.Length == 0) return default;
        int i = Indices.GetValueOrDefault(Parecido(caminho), Indices[Padrao]);
        return new(i + 1, rabo);
    }

    private static Vector2I Origem(int quadro) => new(quadro % 32 * 32, quadro / 32 * 32);
    private int Celula(int parte) => (Numero - 1) * 9 + parte;

    internal void Desenhar(Control painel, Color[] cores, bool mira = false)
    {
        void Pintar(int quadro, Color cor) =>
            painel.DrawTextureRectRegion(Folha, Quadro, new Rect2(Origem(quadro), new Vector2(32, 32)), cor);

        Pintar(mira ? Fundo : Fundo + 1, Colors.White);
        if (!Conhecida) return;
        if (Rabo) Pintar(Celula(8), cores[8]);
        for (int i = 0; i < 8; i++) Pintar(Celula(i), cores[i]);
        painel.DrawTextureRectRegion(Detalhes, Quadro, Tracos(), Colors.White);
    }

    internal int Parte(int x, int y)
    {
        if (!Conhecida || (uint)x >= 32 || (uint)y >= 32) return -1;
        // A textura importada e lida uma vez. Sem GPU, o editor pode ter so o PNG original.
        _pixels ??= DisplayServer.GetName() == "headless" ? Image.LoadFromFile(Arte) : Folha.GetImage();
        if (_pixels == null || _pixels.IsEmpty()) _pixels = Image.LoadFromFile(Arte);
        if (_pixels == null || _pixels.IsEmpty()) return -1;
        for (int i = 0; i < (Rabo ? 9 : 8); i++)
        {
            Vector2I p = Origem(Celula(i));
            if (_pixels.GetPixel(p.X + x, p.Y + y).A > 0.5f) return i;
        }
        return -1;
    }
}
