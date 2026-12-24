using Godot;

namespace Jandirus.Client;

/// <summary>
/// **O ROSTO DO PERSONAGEM NO PAINEL DE LUTA** (o pedido 277, 2026-12-01) -- o dono: *"ter a imagem atual do rosto do personagem (a
/// aparencia muda conforma transforma tb)"*. E o busto da foto dele: sem moldura, a esquerda das barras.
///
/// UM ESPELHO DO BONECO DO MUNDO, e nao um segundo boneco: um `Sprite2D` por camada que o boneco veste AGORA (o corpo, o corpo da forma,
/// a roupa, o cabelo, os olhos, a aureola), cada um com o quadro de frente e parado e a tinta da camada -- quem diz o que e a pilha e o
/// proprio boneco (`CharacterVisual.PilhaDeFrente`; o porque esta no cabecalho do `CharacterVisual.Rosto.cs`). O boneco nao avisa quando
/// troca de cabelo, entao o rosto CONFERE (<see cref="SegundosEntreConferidas"/>) um numero que muda quando a pilha muda
/// (`AssinaturaDeFrente`) e so se refaz quando ele muda: parado, nao custa um sprite novo nem um redesenho.
///
/// (2026-12-14, o pedido 383) A FOTO SEGUE OS OLHOS, no lugar que ja tinham nos corpos de gente. Uma cauda de lado
/// ou uma antena no alto nao tira o rosto do centro. Sem a folha de olhos, o corpo miudo cabe inteiro e o macaco
/// continua mostrando a cabeca e o peito. A escala da HUD continua valendo para o painel todo.
///
/// SEM LUZ E SEM NOITE: o painel mora na camada do HUD, que nao leva a cor da hora nem as luzes do mundo -- o rosto tem a cor da arte.
/// </summary>
public partial class RostoNoPainel : Control
{
	/// <summary>O tamanho da janela do rosto, em px do painel.</summary>
	public static readonly Vector2 Janela = new(104, 88);

	/// <summary>De quanto em quanto tempo o rosto pergunta ao boneco se a pilha mudou, em segundos.</summary>
	private const double SegundosEntreConferidas = 0.2;

	/// <summary>A escala do rosto num corpo de gente (o quadro de 32 px): a maior de todas.</summary>
	private const int EscalaDeGente = 4;

	/// <summary>
	/// O que decide a escala dos corpos maiores: a altura ACESA do corpo (px do boneco) vezes a escala fica perto disto, em px do painel.
	/// O corpo de gente (uns 26 px acesos) daria 6 e para no teto de 4; o macaco (uns 88) da 2.
	/// </summary>
	private const float AlturaVezesEscala = 150f;

	/// <summary>Quantos px do boneco ficam acima do topo do corpo: o cabelo mora ali (seis linhas do quadro de gente, e uma de respiro).</summary>
	private const float FolgaDoCabelo = 7f;

	private readonly Node2D _pilha;
	private readonly List<Sprite2D> _espelhos = [];
	private readonly List<CharacterVisual.CamadaDeFrente> _camadas = [];
	private CharacterVisual? _boneco;
	private long _assinatura;
	private double _ateConferir;

	/// <summary>Quantas camadas o rosto esta desenhando. Pra bancada.</summary>
	public int CamadasDeTeste => _espelhos.Count(e => e.Visible);

	/// <summary>Quantas vezes o rosto foi refeito desde que nasceu. Pra bancada: parado, ele nao se refaz.</summary>
	public int RefeitosDeTeste { get; private set; }

	/// <summary>A escala em que o rosto esta desenhado. Pra bancada.</summary>
	public float EscalaDeTeste => _pilha.Scale.X;

	/// <summary>Quantas vezes o rosto perguntou ao boneco se a pilha mudou. Pra bancada: sao umas cinco por segundo, e nao uma por quadro.</summary>
	public int ConferidasDeTeste { get; private set; }

	/// <summary>Os quadros que o rosto desenha, de baixo pra cima. Pra bancada: e por eles que se ve a pose (de frente) e os olhos abertos.</summary>
	public List<Texture2D?> QuadrosDeTeste => [.. _espelhos.Where(e => e.Visible).Select(e => e.Texture)];

	/// <summary>Os caminhos das folhas que o rosto desenha, de baixo pra cima. Pra bancada: e por eles que se ve que o cabelo trocou.</summary>
	public List<string> FolhasDeTeste =>
		[.. _espelhos.Where(e => e.Visible).Select(e => (e.Texture is AtlasTexture a ? a.Atlas : e.Texture)?.ResourcePath ?? "")];

	public RostoNoPainel()
	{
		CustomMinimumSize = Size = Janela;
		ClipContents = true;
		MouseFilter = MouseFilterEnum.Ignore;
		// (sem filtro proprio: o do projeto ja e o do pixel mais proximo, que nao borra a arte ampliada)
		_pilha = new Node2D { Name = "Pilha" };
		AddChild(_pilha);
	}

	public override void _Process(double delta)
	{
		_ateConferir -= delta;
		if (_ateConferir > 0) return;
		_ateConferir = SegundosEntreConferidas;
		ConferidasDeTeste++;

		// O BONECO PODE NAO EXISTIR AINDA (ver `World.Rosto.cs`), e o que foi guardado pode ter sido solto: sem ele o rosto fica como estava.
		if (_boneco == null || !IsInstanceValid(_boneco)) _boneco = World.Instancia?.BonecoDoJogador;
		if (_boneco == null) return;

		long assinatura = _boneco.AssinaturaDeFrente();
		if (assinatura == _assinatura) return;
		_boneco.PilhaDeFrente(_camadas);
		// PILHA VAZIA = o boneco ainda nao se vestiu, ou a passagem do Majin esta acesa (ela esconde tudo): o ultimo rosto fica, e a
		// assinatura nao e guardada -- a proxima conferida pergunta de novo.
		if (_camadas.Count == 0) return;
		_assinatura = assinatura;
		Refazer();
	}

	/// <summary>Poe um sprite por camada, na ordem da pilha (os sprites sao reaproveitados: o cabelo que troca nao cria no nenhum).</summary>
	private void Refazer()
	{
		RefeitosDeTeste++;
		for (int i = _espelhos.Count; i < _camadas.Count; i++)
		{
			var novo = new Sprite2D();   // centrado, como as camadas do boneco (o padrao do `Sprite2D`)
			_pilha.AddChild(novo);
			_espelhos.Add(novo);
		}

		CharacterVisual.CamadaDeFrente conduz = _camadas[0];
		for (int i = 0; i < _espelhos.Count; i++)
		{
			Sprite2D espelho = _espelhos[i];
			espelho.Visible = i < _camadas.Count;
			if (!espelho.Visible) continue;

			CharacterVisual.CamadaDeFrente c = _camadas[i];
			espelho.Texture = c.Quadro;
			espelho.Position = c.Lugar;
			espelho.Offset = c.Deslocamento;
			espelho.Scale = c.Escala;
			espelho.Modulate = c.Cor;
			CharacterVisual.TingirEspelho(espelho, c);
			if (c.Conduz) conduz = c;
		}
		Enquadrar(conduz);
	}

	// (2026-12-14, o pedido 383) So na dbarra, posar com o mesmo recorte que o personagem do mundo.
	internal void PosarDeTeste(CharacterVisual modelo)
	{
		SetProcess(false);
		modelo.PilhaDeFrente(_camadas);
		if (_camadas.Count > 0) Refazer();
	}

	/// <summary>Centraliza a foto sem alterar o alinhamento das camadas entre si.</summary>
	private void Enquadrar(in CharacterVisual.CamadaDeFrente corpo)
	{
		// A CAIXA ACESA DO CORPO, EM PX DO BONECO: o quadro e centrado no `Offset` e o no escala em volta do proprio lugar.
		Rect2I acesa = CharacterVisual.CaixaAcesaDoQuadro(corpo.Quadro, out float raio);
		foreach (var olhos in _camadas)
		{
			if (!olhos.Olhos) continue;
			// A foto de gente tem o centro dos olhos em (52, 60) a 4x. O porte pode ter ampliado o boneco antes da foto.
			Rect2I luz = CharacterVisual.CaixaAcesaDoQuadro(olhos.Quadro);
			Vector2 pupilas = olhos.Deslocamento - olhos.Quadro.GetSize() / 2 + luz.Position + (Vector2)luz.Size / 2;
			Vector2 centro = olhos.Lugar + olhos.Escala * pupilas;
			float zoom = raio > 0 ? MathF.Floor(Janela.X / (2 * raio)) : EscalaDeGente;
			float fator = zoom / olhos.Escala.Y;
			_pilha.Scale = Vector2.One * fator;
			float x = Janela.X / 2 - centro.X * fator;
			float y = 60f - centro.Y * fator;
			_pilha.Position = new Vector2(x, y);
			return;
		}

		// GoldIcer sobre uma base de 32 traz o rosto na propria folha de 40. Os olhos ficam a 18 px dos pes.
		// (2026-12-21, o pedido 480) Janemba traz as pupilas em (16, 13) na folha de frente. A cauda desloca a caixa do corpo.
		bool janemba = corpo.Quadro is AtlasTexture atlas && atlas.Atlas?.ResourcePath == Geracoes480.PngDoCorpo("A130");
		if (janemba || corpo.Quadro.GetSize() == new Vector2(32, 40))
		{
			Vector2 ponto = corpo.Deslocamento + new Vector2(0, janemba ? -3 : 2);
			_pilha.Scale = Vector2.One * (EscalaDeGente / corpo.Escala.Y);
			_pilha.Position = new Vector2(Janela.X / 2, 60) - (corpo.Lugar + corpo.Escala * ponto) * _pilha.Scale;
			return;
		}

		// O bebe e a larva ficam no pe da folha e nao usam a camada de olhos. Mostrar o corpo acima do risco.
		if (acesa.Size.Y <= 18 && acesa.Size.X <= 24)
		{
			Vector2 miolo = corpo.Deslocamento - corpo.Quadro.GetSize() / 2 + acesa.Position + (Vector2)acesa.Size / 2;
			_pilha.Scale = Vector2.One * (EscalaDeGente / corpo.Escala.Y);
			_pilha.Position = new Vector2(Janela.X / 2, 40) - (corpo.Lugar + corpo.Escala * miolo) * _pilha.Scale;
			return;
		}
		Vector2 canto = corpo.Deslocamento - corpo.Quadro.GetSize() / 2 + acesa.Position;
		float topo = corpo.Lugar.Y + corpo.Escala.Y * canto.Y;
		float meio = corpo.Lugar.X + corpo.Escala.X * (canto.X + acesa.Size.X / 2f);
		// ESCALA INTEIRA: a de gente ate o corpo que cabe nela, e dai pra cima a que mostra o mesmo tanto de corpo (o macaco: 2x).
		// (2026-12-23, o pedido 482) ...depois de tirar a do boneco, que no corpo pequeno e no grande nao e inteira
		float escala = Math.Clamp(MathF.Round(AlturaVezesEscala / Math.Max(acesa.Size.Y, 1f)), 1f, EscalaDeGente) / corpo.Escala.Y;
		_pilha.Scale = new Vector2(escala, escala);
		_pilha.Position = new Vector2(Janela.X / 2 - meio * escala, (FolgaDoCabelo - topo) * escala);
	}
}
