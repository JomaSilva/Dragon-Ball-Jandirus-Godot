using Godot;

namespace Jandirus.Client;

/// <summary>
/// **O PAINEL DE LUTA** -- o canto de cima a esquerda no jeito da foto que o dono mandou (o pedido 277, 2026-12-01): *"faça a barra de
/// informaçoes de vida , ki etc q ficam no canto superior esquerdo ser inspirado nessa aparencia (...) faça o mais proximo possivel da
/// foto q to enviando"*. A foto (`Trailer/bruto/pedido277/referencia-do-dono.png`) e o canto de um jogo de luta: o busto do personagem
/// sem moldura, uma faixa escura comprida de ponta inclinada atras das barras, um rastro azul por cima dela, a vida comprida verde-agua,
/// o Ki amarelo embaixo e um risco azul em arco debaixo do busto.
///
/// O QUE E DAQUI: a faixa escura e o rastro (o <see cref="_Draw"/>, por baixo de tudo), o ROSTO (<see cref="RostoNoPainel"/>), o risco
/// azul por cima do pe dele, o NOME e as quatro barras (<see cref="Barra"/>) nos seus lugares -- em cascata, cada linha comecando mais a
/// esquerda e acabando antes da de cima, como na foto. O que o painel antigo mostrava e ninguem mandou tirar (o BP, o poder em uso, a
/// atividade, a hora, os avisos do corpo) continua, numa chapa de letras logo abaixo: quem a monta e o `Hud`.
///
/// O QUE A FOTO TEM E AQUI NAO TEM, de proposito: os sete bloquinhos em cima da vida e as duas bolinhas a esquerda do busto. No jogo da
/// foto eles contam coisas que este jogo nao tem (barras de vida de reserva, trocas de lutador); desenhados aqui seriam mostradores que
/// nao medem nada. E as barras sao RETAS: a leve descida da foto e perspectiva da camera daquele jogo.
///
/// TAMANHO FIXO (<see cref="Tamanho"/>), e nada desenhado fora dele a direita nem embaixo: a faixa do radio, o chat e as alcas de escala
/// leem o retangulo do painel de status (`Hud.Escala.cs`). A largura tem teto: o painel de status tem de caber a 150% em meia tela de
/// 1280 px (a `--diagjanelas` cobra isso), o que da uns 417 px a 100%.
/// </summary>
public partial class PainelDeLuta : Control
{
	/// <summary>O tamanho do painel, em px (a 100%). A foto do dono tem 341 x 104.</summary>
	public static readonly Vector2 Tamanho = new(372, 100);

	/// <summary>O rosto atual do personagem.</summary>
	public RostoNoPainel Rosto { get; }

	/// <summary>O nome, em cima da faixa.</summary>
	public Label Nome { get; }

	/// <summary>As quatro barras, de cima pra baixo.</summary>
	public Barra Vida { get; }
	public Barra Ki { get; }
	public Barra Vigor { get; }
	public Barra Nutricao { get; }

	public PainelDeLuta()
	{
		CustomMinimumSize = Size = Tamanho;
		MouseFilter = MouseFilterEnum.Ignore;

		Rosto = new RostoNoPainel { Name = "Rosto", Position = new Vector2(0, 8) };
		AddChild(Rosto);

		// O RISCO AZUL, DEPOIS DO ROSTO: ele passa por cima do corte de baixo do busto, como na foto.
		var risco = new Control { Name = "Risco", MouseFilter = MouseFilterEnum.Ignore };
		risco.Draw += () => DesenharORisco(risco);
		AddChild(risco);

		// O NOME E DE QUEM O ESCOLHEU: com o jogo em ingles, um personagem chamado "Lobo" continua "Lobo" (ver `Idioma`). Ele fica FORA da
		// faixa escura, em cima do rastro azul: o contorno preto e o que o segura sobre um chao claro (o mesmo da `Tema.Legenda`).
		Nome = new Label { Name = "Nome", Text = "...", AutoTranslateMode = AutoTranslateModeEnum.Disabled, Position = new Vector2(110, 0) };
		Nome.AddThemeFontSizeOverride("font_size", 16);
		Nome.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.9f));
		Nome.AddThemeConstantOverride("outline_size", 5);
		AddChild(Nome);

		Vida = new Barra(Barra.Jeito.Vida, "VIDA", 244, Tema.VidaDeLuta, Tema.VidaDeLutaClara) { Name = "Vida", Position = new Vector2(112, 41) };
		AddChild(Vida);
		Ki = new Barra(Barra.Jeito.Ki, "KI", 180, Tema.KiDeLuta, Tema.KiDeLutaFundo) { Name = "Ki", Position = new Vector2(98, 57) };
		AddChild(Ki);
		Vigor = new Barra(Barra.Jeito.Fina, "VIGOR", 140, Tema.VigorDeLuta, Tema.VigorDeLutaClaro) { Name = "Vigor", Position = new Vector2(104, 76) };
		AddChild(Vigor);
		Nutricao = new Barra(Barra.Jeito.Fina, "NUTRIÇÃO", 124, Tema.NutricaoDeLuta, Tema.NutricaoDeLutaClara) { Name = "Nutricao", Position = new Vector2(106, 88) };
		AddChild(Nutricao);
	}

	// =====================================================================
	// OS ENFEITES -- os quatro desenhos fixos do painel, em px dele. Publicos pra bancada medir NA FOTO o que foi pintado (o robo
	// `--diagbarra` tira os pontos de amostra destas listas, pela `NaTelaDeTeste`), e nao uma copia dos numeros.
	// =====================================================================
	/// <summary>O degrau da VIDA da faixa escura: vai ate a ponta direita do painel, que e inclinada como as barras.</summary>
	public static readonly Vector2[] FaixaDaVida = [new(100, 23), new(372, 23), new(360, 54), new(88, 54)];

	/// <summary>O degrau de BAIXO da faixa (o Ki, o vigor e a nutricao, com as legendas), mais curto. A ponta esquerda dos dois some atras do rosto.</summary>
	public static readonly Vector2[] FaixaDeBaixo = [new(88, 54), new(346, 54), new(330, 99), new(72, 99)];

	/// <summary>
	/// O rastro azul-petroleo: sai de tras do cabelo (a esquerda, cheio e mais grosso) e some no caminho (a direita, em fio), por cima da
	/// faixa e por baixo do nome. Na foto do dono ele some antes do meio da barra de vida.
	/// </summary>
	public static readonly Vector2[] Rastro = [new(44, 14), new(250, 20), new(250, 22), new(44, 21)];

	/// <summary>
	/// O risco azul em arco debaixo do busto: do rabo (a esquerda) a ponta (o quinto ponto, a direita, que sobe), e de volta por baixo.
	/// Ele passa por cima do pe do rosto (as ultimas linhas da janela dele).
	/// </summary>
	public static readonly Vector2[] Risco =
	[
		new(6, 85), new(26, 91.5f), new(52, 94), new(80, 92), new(112, 82),
		new(88, 97.5f), new(56, 100), new(28, 97),
	];

	/// <summary>Um ponto do painel (px dele, a 100%) NA TELA (pixel da janela). Pra regua de pixel do robo.</summary>
	public Vector2 NaTelaDeTeste(Vector2 doPainel) => GetGlobalTransformWithCanvas() * doPainel;

	/// <summary>A faixa escura atras das barras (dois degraus) e o rastro azul em cima dela -- por baixo do rosto, do nome e das barras.</summary>
	public override void _Draw()
	{
		// mais aberta em cima e mais fechada embaixo, como a faixa da foto (la ela so escurece o ceu; aqui fecha um pouco mais, porque as
		// legendas moram em cima dela e o chao do jogo pode ser claro)
		Color cima = new(Tema.FaixaDeLuta, 0.5f), baixo = new(Tema.FaixaDeLuta, 0.8f);
		DrawPolygon(FaixaDaVida, [cima, cima, baixo, baixo]);
		DrawLine(FaixaDaVida[1], FaixaDaVida[2], baixo, 1f, true);
		DrawPolygon(FaixaDeBaixo, [baixo, baixo, baixo, baixo]);
		DrawLine(FaixaDeBaixo[1], FaixaDeBaixo[2], baixo, 1f, true);

		Color cheio = new(Tema.RastroDeLuta, 0.9f), some = new(Tema.RastroDeLuta, 0f);
		DrawPolygon(Rastro, [cheio, some, some, cheio]);
	}

	/// <summary>O risco azul em arco debaixo do busto: escuro no rabo, claro na ponta.</summary>
	private static void DesenharORisco(Control risco)
	{
		Color rabo = Tema.RiscoDeLuta, ponta = Tema.RiscoDeLutaClaro;
		risco.DrawPolygon(Risco,
		[
			rabo, rabo.Lerp(ponta, 0.2f), rabo.Lerp(ponta, 0.5f), rabo.Lerp(ponta, 0.8f), ponta,
			rabo.Lerp(ponta, 0.7f), rabo.Lerp(ponta, 0.35f), rabo.Lerp(ponta, 0.1f),
		]);
	}
}
