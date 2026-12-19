using Godot;

namespace Jandirus.Client;

// (2026-12-18, o pedido 437) A mira usa a base de quem esta marcado. Sem alvo, ela acompanha o proprio jogador.
// O clique e o destaque usam as mesmas mascaras. O combate ainda sorteia o lado de bracos e pernas.
public partial class ZonePicker : Control
{
    public const int Escala = 3;
    public const string SelDoRabo = "tail";
    private static readonly string[] Nomes = ["", "head", "chest", "groin", "r_arm", "r_leg", SelDoRabo];
    private static readonly byte[] Zonas = [1, 2, 3, 3, 4, 4, 5, 5, 6];
    private static readonly Color Azul = new("8cd2eb"), Aceso = new("ff453d");
    private readonly Color[] _cores = new Color[Zonas.Length];
    private readonly LeitorDeSilhueta _leitor = new();
    private Silhueta _alvo;
    private byte _zona;

    public override void _Ready()
    {
        Size = CustomMinimumSize = Silhueta.Tamanho;
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Stop;
        TooltipText = "Onde mirar (clique na silhueta ou use 0 a 6)";
        Array.Fill(_cores, Azul);
        if (GameClient.Instance is { } cli)
        {
            cli.MiraMudou += DoTeclado;
            cli.AlvoMudou += AoMarcar;
            Acompanhar(cli);
            DoTeclado(cli.ZonaMirada);
        }
    }

    public override void _ExitTree()
    {
        if (GameClient.Instance is not { } cli) return;
        cli.MiraMudou -= DoTeclado;
        cli.AlvoMudou -= AoMarcar;
    }

    public override void _Process(double delta)
    {
        if (GameClient.Instance is { } cli) Acompanhar(cli);
    }

    private void AoMarcar(int _)
    {
        if (GameClient.Instance is { } cli) Acompanhar(cli);
    }

    internal bool PodeMirarRabo
    {
        get
        {
            if (GameClient.Instance is { } cli) Acompanhar(cli);
            return _alvo.Rabo;
        }
    }

    private void Acompanhar(GameClient cli)
    {
        bool proprio = cli.AlvoId == 0;
        var atual = _leitor.Ler(proprio ? cli.LocalId : cli.AlvoId, proprio);
        if (_alvo == atual) return;
        _alvo = atual;
        // A ficha pode chegar depois da trava. So desfazer a mira na cauda quando o corpo for conhecido.
        if (_alvo.Conhecida && !_alvo.Rabo && cli.ZonaMirada == 6) cli.SendAim(0);
        QueueRedraw();
    }

    public override void _Draw() => _alvo.Desenhar(this, _cores, mira: true);

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } m) return;
        Clicar(Mathf.FloorToInt(m.Position.X / Escala), Mathf.FloorToInt(m.Position.Y / Escala));
        AcceptEvent();
    }

    private void Clicar(int x, int y)
    {
        if (GameClient.Instance is not { } cli) return;
        Acompanhar(cli);
        int p = _alvo.Parte(x, y);
        if (p >= 0) cli.SendAim(Zonas[p]);
    }

    private void DoTeclado(byte zona)
    {
        _zona = zona;
        for (int i = 0; i < Zonas.Length; i++) _cores[i] = Zonas[i] == zona ? Aceso : Azul;
        QueueRedraw();
    }

    public string SelecionadoDeTeste => _zona < Nomes.Length ? Nomes[_zona] : "";
    // A bancada antiga mede de baixo para cima, a partir de 1.
    public void ClicarDeTeste(int x, int y) => Clicar(x - 1, 32 - y);
}
