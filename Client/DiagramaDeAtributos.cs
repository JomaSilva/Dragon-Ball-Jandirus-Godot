using Godot;

namespace Jandirus.Client;

/// <summary>
/// (2026-12-01, o pedido 278) O DIAGRAMA DOS ATRIBUTOS do cartao "Atributos" da aba Stats do menu P -- dono, com a foto de um radar de
/// jogo de luta: *"no menu P onde mostra os stats, trocar por esse diagrama q to mandando na imagem, pra cada stats do jogo, assim
/// ficando visivel os melhores e piores stats do personagem"*.
///
/// UM EIXO POR ATRIBUTO, em sentido horario a partir do topo, e a ponta de cada um a `valor / maior` do raio: o MAIOR atributo encosta
/// no contorno e os outros ficam pra tras na proporcao -- a mesma regua das barras que estavam aqui (nao existe "atributo maximo" no
/// jogo; o que se quer ver e o PERFIL). O desenho e o da foto: o disco azul-escuro com o aro azul, o poligono preto de contorno claro
/// com os raios e a grade, e por cima o poligono LARANJA do valor, de borda acesa. Em cada ponta, a PLAQUETA escura com o nome em
/// amarelo e, embaixo, o numero e o alto/medio/baixo na cor -- o texto que a linha de antes escrevia, inteiro.
///
/// AS LETRAS SAO `Label` (e nao `DrawString`): e por elas que o ingles entra (`TraducaoDoJogo`), e a coluna de cada plaqueta leva o
/// metadado `linha` com o nome do atributo, que e por onde `MenuJogo.ValorDesenhado` le o valor escrito.
/// O DESENHO E SO `_Draw` com cor por vertice: nao ha material nem shader novo, entao nada entra no aquecimento.
/// </summary>
public partial class DiagramaDeAtributos : Control
{
	/// <summary>Um eixo: o nome do atributo, o valor cru (a ponta), o texto do valor (o "22   (alto)" da linha de antes) e a cor dele.</summary>
	public readonly record struct Eixo(string Nome, float Valor, string Texto, Color Cor);

	// AS MEDIDAS, em pixels a escala 1. O cartao da aba tem ~340 px de miolo na janela padrao do menu (760 x 580), e o raio encolhe com
	// a largura. A LARGURA MINIMA e a do raio 60 (2 x (60 + 82)): com menos que isso a plaqueta de cima encosta nas das diagonais (a de
	// cima tem ~90 px, e a quina da diagonal fica a 0,707 x (raio + 10) do meio). Com o menu na janela minima (520 x 320) o cartao ainda
	// tem uns 292 px -- quem o segura e a linha mais comprida dos Vitais --, e a pagina ganha rolagem horizontal antes de o diagrama apertar.
	private const float Altura = 262f, LarguraMinima = 284f, RaioMaximo = 88f, FolgaDosLados = 82f;
	/// <summary>Da ponta do eixo ao canto de dentro da plaqueta dele.</summary>
	private const float FolgaDaPlaqueta = 10f;
	/// <summary>Quanto o disco passa do contorno; o aro azul fica na beira dele.</summary>
	private const float Aro = 12f;
	/// <summary>Os aneis da grade, em fracao do raio.</summary>
	private static readonly float[] Grade = [0.25f, 0.5f, 0.75f];
	/// <summary>A letra da plaqueta: o nome em 11 px e o valor em 10 (o tamanho das pilulas do menu) -- com o valor em 11 a plaqueta dos
	/// lados ("Velocidade", e em ingles o "(average)") nao cabia entre a ponta do eixo e a borda do cartao, e cobria a ponta.</summary>
	private const int LetraDoNome = 11, LetraDoValor = 10;

	// AS CORES DO DISCO E DA PLAQUETA, medidas na foto do dono (2026-12-01). O laranja do valor e o da casa (`Tema.Destaque`), e as
	// linhas claras sao a cor do texto.
	private static readonly Color Disco = new("243a63"), AroAzul = new("2c7fe6"), AroClaro = new("63c0f5");
	private static readonly Color Fundo = new("05060c"), Plaqueta = new("0a1634"), Letra = new("f3e07a"), Brilho = new("ffd27a");

	private readonly Eixo[] _eixos;
	private readonly float _maior;
	private readonly PanelContainer[] _plaquetas;

	public DiagramaDeAtributos(Eixo[] eixos)
	{
		_eixos = eixos;
		foreach (Eixo e in eixos) _maior = Math.Max(_maior, e.Valor);
		CustomMinimumSize = new Vector2(LarguraMinima, Altura);
		_plaquetas = new PanelContainer[eixos.Length];
		for (int i = 0; i < eixos.Length; i++)
		{
			AddChild(_plaquetas[i] = Montar(eixos[i]));
			// (a letra muda de largura com a lingua e com a fonte do tema: a plaqueta volta pro lugar)
			_plaquetas[i].MinimumSizeChanged += Arrumar;
		}
		Resized += Arrumar;
	}

	private Vector2 Centro => Size / 2;
	private float Raio => Math.Min(Size.X / 2 - FolgaDosLados, RaioMaximo);

	/// <summary>O eixo `i` aponta pra onde: o 0 pra cima, e os outros em sentido horario.</summary>
	private Vector2 Direcao(int i)
	{
		float a = Mathf.Tau * i / _eixos.Length;
		return new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
	}

	/// <summary>A ponta do eixo `i` em fracao do raio: o maior atributo vale 1, quem nao tem valor (ou a ficha zerada) fica no centro.</summary>
	private float Fracao(int i) => _maior > 0 ? Math.Max(_eixos[i].Valor / _maior, 0f) : 0f;

	/// <summary>Os pontos de um anel fechado (o primeiro repetido no fim), cada eixo na fracao que a funcao der.</summary>
	private Vector2[] Anel(Func<int, float> fracao)
	{
		var p = new Vector2[_eixos.Length + 1];
		for (int i = 0; i < p.Length; i++) p[i] = Centro + Direcao(i % _eixos.Length) * Raio * fracao(i % _eixos.Length);
		return p;
	}

	private static PanelContainer Montar(Eixo e)
	{
		var chapa = new PanelContainer();
		var estilo = new StyleBoxFlat
		{
			BgColor = Plaqueta,
			ContentMarginLeft = 7, ContentMarginRight = 7, ContentMarginTop = 1, ContentMarginBottom = 2,
		};
		estilo.SetCornerRadiusAll(8);
		chapa.AddThemeStyleboxOverride("panel", estilo);
		var coluna = new VBoxContainer();
		coluna.AddThemeConstantOverride("separation", -2);
		coluna.SetMeta("linha", e.Nome);
		coluna.AddChild(Letreiro(e.Nome, Letra, LetraDoNome));
		coluna.AddChild(Letreiro(e.Texto, e.Cor, LetraDoValor));
		chapa.AddChild(coluna);
		return chapa;
	}

	private static Label Letreiro(string texto, Color cor, int tamanho)
	{
		var l = new Label { Text = texto, HorizontalAlignment = HorizontalAlignment.Center };
		l.AddThemeFontSizeOverride("font_size", tamanho);
		l.AddThemeColorOverride("font_color", cor);
		return l;
	}

	/// <summary>Poe cada plaqueta na ponta do eixo dela, do lado de FORA, sem sair do controle pelos lados. Roda quando o tamanho ou uma letra muda.</summary>
	private void Arrumar()
	{
		for (int i = 0; i < _plaquetas.Length; i++)
		{
			Vector2 t = _plaquetas[i].GetCombinedMinimumSize(), d = Direcao(i);
			// (a plaqueta encosta na ponta pelo lado de DENTRO dela: a de cima pela base, a da direita pela esquerda, as diagonais pela quina)
			Vector2 canto = Centro + d * (Raio + FolgaDaPlaqueta) - t * (Vector2.One - d.Round()) / 2;
			_plaquetas[i].Position = new Vector2(Math.Clamp(canto.X, 0, Math.Max(Size.X - t.X, 0)), canto.Y);
			_plaquetas[i].Size = t;
		}
	}

	public override void _Draw()
	{
		DesenhosDeTeste++;
		Vector2 c = Centro;
		float r = Raio;

		// O DISCO E O ARO (o arco liso por cima da beira serrilhada do circulo)
		DrawCircle(c, r + Aro, Disco);
		DrawArc(c, r + Aro, 0, Mathf.Tau, 64, AroAzul, 4f, true);
		DrawArc(c, r + Aro + 3.5f, 0, Mathf.Tau, 64, new Color(AroClaro, 0.6f), 1.5f, true);

		// O POLIGONO PRETO, A GRADE, OS RAIOS E O CONTORNO
		Vector2[] contorno = Anel(_ => 1f);
		DrawColoredPolygon(contorno[..^1], Fundo);
		foreach (float f in Grade) DrawPolyline(Anel(_ => f), new Color(Tema.Texto, 0.22f), 1f, true);
		for (int i = 0; i < _eixos.Length; i++) DrawLine(c, contorno[i], new Color(Tema.Texto, 0.3f), 1f, true);
		DrawPolyline(contorno, Tema.Texto, 2f, true);

		// O VALOR: um leque de triangulos a partir do centro (o perfil pode ser concavo), mais fechado na beira que no meio. Com a ficha
		// zerada (ou com um atributo que nao e numero: o maior deixa de ser positivo) todas as pontas ficam no centro e nada aparece.
		Vector2[] valor = Anel(Fracao);
		Color meio = new(Tema.Destaque, 0.3f), beira = new(Tema.Destaque, 0.72f);
		// (o gomo sem area -- um atributo em zero -- vai pro motor assim mesmo: o triangulo chato passa calado, medido em 2026-12-01)
		for (int i = 0; i < _eixos.Length; i++) DrawPolygon([c, valor[i], valor[i + 1]], [meio, beira, beira]);
		DrawPolyline(valor, new Color(Brilho, 0.35f), 5f, true);
		DrawPolyline(valor, Tema.Destaque, 2f, true);
	}

	// ============================ AS PORTAS DE BANCADA (`--diagdiagrama`) ============================
	public int DesenhosDeTeste { get; private set; }
	public int EixosDeTeste => _eixos.Length;
	public string NomeDeTeste(int i) => _eixos[i].Nome;
	public float FracaoDeTeste(int i) => Fracao(i);
	public float RaioDeTeste => Raio;
	/// <summary>O ponto do eixo `i` a `fracao` do raio, em pixels da tela (a fracao 0 e o centro).</summary>
	public Vector2 PontoNaTelaDeTeste(int i, float fracao) => GetGlobalTransformWithCanvas() * (Centro + Direcao(i) * Raio * fracao);
	public Rect2 PlaquetaNaTelaDeTeste(int i) => _plaquetas[i].GetGlobalRect();
}
