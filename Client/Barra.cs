using Godot;

namespace Jandirus.Client;

/// <summary>
/// **UMA BARRA DO PAINEL DE LUTA** -- o canto de cima a esquerda (`PainelDeLuta`), no jeito da foto que o dono mandou no pedido 277
/// (2026-12-01): *"faça a barra de informaçoes de vida , ki etc q ficam no canto superior esquerdo ser inspirado nessa aparencia (...) a
/// barra amarela seria o ki, o ki em 100% ela fica cheia e brilhando pulsando lentamente, ao passar de 100% de ki, uma barra roxa começa a
/// subir cobrindo o amarelo (no estilo q era no budokai tenkaichi 3) teriam mais 2 barras abaixo do ki, a do vigor e da nutriçao"*.
///
/// TRES JEITOS, um desenho so por barra (<see cref="_Draw"/>, sem shader nem material: o poligono com cor por vertice e o material padrao
/// do canvas, o mesmo dos botoes do jogo -- ver `EstiloDeBotao` --, que ja esta montado desde o lobby):
///
///   * <see cref="Jeito.Vida"/> -- a comprida, em paralelogramo: o degrade que clareia pra ponta, o TRACO do desmaio (o pedido 127) e o
///     pedaco PALHA da vida que acabou de ser perdida (a ponta clara da barra da foto), que espera um instante e encolhe sozinho, metade
///     do comprimento da barra por segundo. O palha e so desenho: ele lembra onde a barra estava, e nenhuma regra do jogo o le.
///   * <see cref="Jeito.Ki"/> -- CINCO GOMOS, como na foto e no Budokai Tenkaichi 3: o gomo CHEIO e uma capsula amarela, o que esta
///     enchendo e um fio amarelo sobre o traco escuro, o vazio e so o traco. Com o Ki em 100% ou mais as cinco capsulas ganham um HALO
///     que pulsa devagar (<see cref="PeriodoDoPulso"/>); acima de 100% o ROXO cobre o amarelo da esquerda pra direita, e chega ao fim da
///     barra quando o Ki chega ao teto de carga do personagem (<see cref="Teto"/>, o `SheetState.TrilhoDeKi`: 1,4 de fabrica, ate 2,25).
///   * <see cref="Jeito.Fina"/> -- o vigor e a nutricao, embaixo do Ki.
///
/// O NUMERO CONTINUA DO LADO, num `Label` so dele (<see cref="TextoDeTeste"/> e o "NN%" cru, que pode passar de 100): a barra sozinha
/// nao basta -- "quase cheia" e "cheia" sao o mesmo desenho a dois pixels de distancia --, e o rotulo diz o que e sem decorar a cor.
///
/// ============================ O MODELO DO KI MUDOU COM O DESENHO ============================
/// Ate o pedido 277 a barra de Ki era um TRILHO do tamanho do teto de carga, com um traco no ponto dos 100% e o excedente noutra cor a
/// direita dele. O dono pediu o do Budokai Tenkaichi 3: a 100% a barra esta CHEIA, e o que passa disso sobe POR CIMA dela, em roxo. O que
/// cada porta de bancada devolve acompanha o desenho: <see cref="PreenchimentoDeTeste"/> e o quanto do comprimento esta colorido (cheio
/// em 100%), e <see cref="SobrecargaDeTeste"/> o quanto dele o roxo cobre.
/// ==========================================================================================
/// </summary>
public partial class Barra : Control
{
	/// <summary>O desenho da barra -- ver o cabecalho da classe.</summary>
	public enum Jeito { Vida, Ki, Fina }

	/// <summary>Quantos gomos a barra de Ki tem: cinco, como a da foto (a capsula mais os quatro tracos) e a do Budokai Tenkaichi 3.</summary>
	public const int Gomos = 5;

	/// <summary>O vao entre dois gomos, em px.</summary>
	private const float VaoDoGomo = 5f;

	/// <summary>Quanto o miolo da capsula de um gomo cheio recua da capsula de fora, em px: dos lados e em cima e embaixo.</summary>
	private const float RecuoDoMiolo = 4.5f, RecuoDoMioloEmCima = 3.5f;

	/// <summary>Quanto a ponta inclina, em fracao da ALTURA: o topo anda isso pra direita (o paralelogramo da foto).</summary>
	private const float Inclinacao = 0.6f;

	/// <summary>A moldura escura em volta do que enche, em px.</summary>
	private const float Borda = 1f;

	/// <summary>Uma volta do pulso do halo, em segundos -- "pulsando lentamente".</summary>
	public const double PeriodoDoPulso = 2.4;

	/// <summary>Quanto tempo o pedaco palha fica parado antes de encolher, e quanto do comprimento ele encolhe por segundo.</summary>
	private const double EsperaDoRastro = 0.45, QuedaDoRastro = 0.5;

	/// <summary>
	/// SO PRA BANCADA: o relogio da barra para -- o halo nao pulsa e o palha nao encolhe. Quem compara DUAS FOTOS do painel pra medir
	/// outra coisa (a letra redesenhada da `--diagjanelas`) precisa do painel parado entre elas. Falso em jogo, sempre.
	/// </summary>
	public static bool RelogioParadoDeTeste;

	private readonly Jeito _jeito;
	private readonly Color _cor, _clara;
	private readonly Label _txt;
	private double _valor = 1, _teto = 1, _limiar;

	/// <summary>Ate onde o palha vai (razao do comprimento) e quanto falta pra ele comecar a encolher. So a <see cref="Jeito.Vida"/> usa.</summary>
	private double _rastro = 1, _esperaDoRastro;

	/// <summary>
	/// A barra ja recebeu um valor? O primeiro e sempre escrito (mesmo igual ao de fabrica), e a primeira vida que chega nao deixa palha:
	/// quem entra no jogo ferido nao "acabou de apanhar". O <see cref="Recomecar"/> a poe de novo nesse comeco.
	/// </summary>
	private bool _jaTeveValor;

	/// <summary>A fase do pulso do halo, em radianos.</summary>
	private double _fase;

	/// <summary>
	/// UM TRACO NESTA RAZAO DO COMPRIMENTO -- 0 = sem traco (o padrao). A VIDA o usa no ponto do desmaio (`Regras.LimiarQuebra`, 20%):
	/// abaixo dele a parte que derruba nocauteia (o pedido 127, de 2026-10-27). Escrito uma vez, por quem monta a barra, antes do primeiro
	/// desenho: nao pede redesenho.
	/// </summary>
	public double Limiar
	{
		get => _limiar;
		set => _limiar = value;
	}

	/// <summary>
	/// O TETO DE CARGA, em razao: onde o roxo acaba de cobrir a barra. 1 = a barra de sempre, sem roxo (a vida, o vigor e a nutricao); o
	/// que nao passa de 1 nao tem roxo (ver <see cref="Cobertura"/>). Nao pede redesenho: abaixo de 100% de Ki o teto nao aparece, e de
	/// 99,5% pra cima a barra ja se redesenha a cada quadro (o halo).
	/// </summary>
	public double Teto
	{
		get => _teto;
		set => _teto = value;
	}

	/// <summary>
	/// O valor, em razao, SEM corte em 1 (o Ki passa de 100%). O piso em zero fica: razao negativa viraria desenho invertido.
	///
	/// A FICHA CHEGA CINCO VEZES POR SEGUNDO e o `Hud` escreve as quatro barras a cada uma, quase sempre com o valor que ja estava: o
	/// que nao mudou nao reescreve o numero nem redesenha a barra (este escritor sai cedo).
	/// </summary>
	public double Valor
	{
		get => _valor;
		set
		{
			double novo = Math.Max(value, 0);
			if (_jaTeveValor && novo == _valor) return;
			if (_jeito == Jeito.Vida)
			{
				double antes = Math.Clamp(_valor, 0, 1), agora = Math.Clamp(novo, 0, 1);
				if (!_jaTeveValor || agora >= _rastro) _rastro = agora;   // a vida que volta engole o palha
				else if (agora < antes) _esperaDoRastro = EsperaDoRastro;   // apanhou: o palha fica onde a barra estava, e espera
			}
			_jaTeveValor = true;
			_valor = novo;
			Reaplicar();
		}
	}

	/// <summary>
	/// O PROXIMO VALOR E UM COMECO, e nao uma mudanca: ele e escrito sem deixar palha. O `Hud` pede quando a vida da barra troca de FONTE
	/// -- nos primeiros quadros ela vale a media da ficha, e a primeira vida que vem do corpo (a pior parte que derruba) pode ser bem
	/// menor sem ninguem ter apanhado (achado da revisao do pedido 277: quem entrava ferido via o palha de um golpe que nao levou).
	/// </summary>
	public void Recomecar() => _jaTeveValor = false;

	/// <summary>
	/// A partir de quanto o Ki ja conta como CHEIO: de 99,5% pra cima o numero ao lado escreve "100%", e a barra tem de dizer o mesmo --
	/// as cinco capsulas e o halo. Sem isto um Ki parado em 99,8% leria "100%" ao lado de um ultimo gomo em fio, apagado.
	/// </summary>
	private const double QuaseCheio = 0.995;

	/// <summary>Quanto do comprimento esta COLORIDO, de 0 a 1: a 100% a barra esta cheia, e o que passa disso e do <see cref="Cobertura"/>.</summary>
	private double Enchimento => Acesa ? 1 : Math.Clamp(_valor, 0, 1);

	/// <summary>
	/// Quanto do comprimento o ROXO cobre, de 0 a 1: zero ate os 100%, e dali ate o <see cref="Teto"/> em linha reta -- a 120% com o teto
	/// de fabrica (1,4) ele cobre a metade.
	/// </summary>
	private double Cobertura => _teto > 1 && _valor > 1 ? Math.Clamp((_valor - 1) / (_teto - 1), 0, 1) : 0;

	/// <summary>O halo esta aceso? Com o Ki em 100% ou mais (<see cref="QuaseCheio"/>) -- "o ki em 100% ela fica cheia e brilhando".</summary>
	private bool Acesa => _jeito == Jeito.Ki && _valor >= QuaseCheio;

	// =====================================================================
	// AS PORTAS DE BANCADA -- o que a barra escreveu e desenhou, e nao o que se mandou pra ela
	// =====================================================================
	/// <summary>O numero ao lado, como saiu: "NN%", cru (pode passar de 100). Pra bancada.</summary>
	public string TextoDeTeste => _txt.Text;

	/// <summary>Quanto do comprimento o desenho coloriu, de 0 a 1 (<see cref="Enchimento"/>). Pra bancada.</summary>
	public double PreenchimentoDeTeste => Enchimento;

	/// <summary>Quanto do comprimento o roxo cobriu, de 0 a 1, ou 0 quando ele nao esta na tela (<see cref="Cobertura"/>). Pra bancada.</summary>
	public double SobrecargaDeTeste => Cobertura;

	/// <summary>O teto de carga que a barra guardou (onde o roxo acaba) -- e nao o que se mandou pra ela. Pra bancada.</summary>
	public double TetoDeTeste => _teto;

	/// <summary>Onde o traco do <see cref="Limiar"/> ficou no comprimento, ou 0 quando ele nao e desenhado. Pra bancada.</summary>
	public double LimiarDeTeste => TemTraco ? _limiar : 0;

	/// <summary>
	/// Ate onde vai o pedaco palha da vida recem-perdida, em razao do comprimento. Pra bancada: na VIDA e igual ao preenchimento quando nao
	/// ha palha; as outras barras nao o movem (fica no 1 de nascenca: so a vida tem palha).
	/// </summary>
	public double RastroDeTeste => _rastro;

	/// <summary>A forca do halo no ultimo desenho, de 0 a 1 (0 = sem halo). Pra bancada: e a prova de que o pulso anda.</summary>
	public float HaloDeTeste { get; private set; }

	/// <summary>Quantas vezes a barra se desenhou. Pra bancada: parada e sem halo (o Ki abaixo de 99,5%), ela nao se redesenha por quadro.</summary>
	public int DesenhosDeTeste { get; private set; }

	/// <summary>
	/// O RETANGULO DA LINHA DO MEIO do que enche, NA TELA (pixel da janela): a barra e um paralelogramo, e na altura do meio a razao `r` do
	/// comprimento cai em `X + r * W` deste retangulo -- e a conta que a regua de pixel do robo faz pra achar o traco na foto.
	/// </summary>
	public Rect2 TrilhoNaTelaDeTeste
	{
		get
		{
			Transform2D t = GetGlobalTransformWithCanvas();
			Vector2 a = t * new Vector2(NoMiolo(0, 0.5f).X, Borda), b = t * new Vector2(NoMiolo(1, 0.5f).X, Size.Y - Borda);
			return new Rect2(a, b - a);
		}
	}

	/// <summary>O retangulo de um gomo da barra de Ki NA TELA (pixel da janela), de 0 a <see cref="Gomos"/> - 1. Pra regua de pixel do robo.</summary>
	public Rect2 GomoNaTelaDeTeste(int i)
	{
		Transform2D t = GetGlobalTransformWithCanvas();
		Vector2 a = t * new Vector2(i * (LarguraDoGomo + VaoDoGomo), 0), b = t * new Vector2(i * (LarguraDoGomo + VaoDoGomo) + LarguraDoGomo, Size.Y);
		return new Rect2(a, b - a);
	}

	/// <summary>
	/// O MIOLO de um gomo da barra de Ki NA TELA (pixel da janela): o retangulo de dentro da capsula de dentro, sem as pontas redondas.
	/// Com o gomo cheio ele e uma cor so -- a do miolo --, que o halo nao alcanca: e onde a regua de pixel le "a cor da barra de Ki".
	/// </summary>
	public Rect2 MioloDoGomoNaTelaDeTeste(int i)
	{
		Transform2D t = GetGlobalTransformWithCanvas();
		float x = i * (LarguraDoGomo + VaoDoGomo), ponta = Size.Y / 2 - RecuoDoMioloEmCima + 0.5f;
		Vector2 a = t * new Vector2(x + RecuoDoMiolo + ponta, RecuoDoMioloEmCima + 1f);
		Vector2 b = t * new Vector2(x + LarguraDoGomo - RecuoDoMiolo - ponta, Size.Y - RecuoDoMioloEmCima - 1f);
		return new Rect2(a, b - a);
	}

	/// <param name="jeito">O desenho.</param>
	/// <param name="rotulo">O nome ao lado do numero ("VIDA", "KI"...).</param>
	/// <param name="comprimento">O comprimento da barra, em px.</param>
	/// <param name="cor">A cor do que enche (na capsula do Ki, a de fora).</param>
	/// <param name="clara">A cor da ponta do degrade (na capsula do Ki, a do miolo).</param>
	public Barra(Jeito jeito, string rotulo, float comprimento, Color cor, Color clara)
	{
		_jeito = jeito;
		_cor = cor;
		_clara = clara;
		MouseFilter = MouseFilterEnum.Ignore;
		CustomMinimumSize = Size = new Vector2(comprimento, jeito switch { Jeito.Vida => 10f, Jeito.Ki => 12f, _ => 6f });

		// A LEGENDA: o rotulo e o numero, cada um no seu `Label` (o numero sozinho: a bancada o le como "NN%"). Na vida ela fica em cima
		// da ponta direita da barra; nas outras, a direita, na altura do meio.
		var legenda = new HBoxContainer();
		legenda.AddThemeConstantOverride("separation", 4);
		legenda.AnchorLeft = legenda.AnchorRight = 1;
		if (jeito == Jeito.Vida)
		{
			legenda.GrowHorizontal = GrowDirection.Begin;
			legenda.GrowVertical = GrowDirection.Begin;
			legenda.OffsetBottom = -1;
		}
		else
		{
			legenda.AnchorTop = legenda.AnchorBottom = 0.5f;
			legenda.GrowVertical = GrowDirection.Both;
			legenda.OffsetLeft = legenda.OffsetRight = 7;
		}
		AddChild(legenda);

		Label nome = Tema.Rotulo(rotulo);
		ComContorno(nome);
		legenda.AddChild(nome);

		_txt = new Label();
		_txt.AddThemeFontSizeOverride("font_size", 11);
		ComContorno(_txt);
		legenda.AddChild(_txt);

		Reaplicar();
	}

	/// <summary>A letra da legenda fica sobre a faixa escura do painel, que e meio transparente: o contorno a segura num chao claro.</summary>
	private static void ComContorno(Label l)
	{
		l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
		l.AddThemeConstantOverride("outline_size", 3);
	}

	private void Reaplicar()
	{
		// O NUMERO SAI CRU. E o pedido do dono de sempre, e e o que o menu P escreve.
		_txt.Text = $"{_valor * 100:0}%";

		// abaixo de um quinto o numero fica VERMELHO: e o aviso que se ve pelo canto do olho. Acima do tanque ele fica LARANJA -- nao e
		// alarme, e "voce esta carregado".
		_txt.AddThemeColorOverride("font_color", _valor > 1 ? Tema.Destaque : _valor < 0.2 ? Tema.Perigo : Tema.Texto);

		SetProcess(Acesa || TemPalha);
		QueueRedraw();
	}

	/// <summary>O pedaco palha esta na tela? So a vida o tem, e so enquanto ele nao alcanca a barra.</summary>
	private bool TemPalha => _jeito == Jeito.Vida && _rastro > Enchimento;

	/// <summary>O relogio da barra: o pulso do halo e o palha que encolhe. So roda enquanto um dos dois esta na tela (ver <see cref="Reaplicar"/>).</summary>
	public override void _Process(double delta)
	{
		if (RelogioParadoDeTeste) return;

		if (Acesa) _fase += delta * Mathf.Tau / PeriodoDoPulso;
		if (TemPalha)
		{
			if (_esperaDoRastro > 0) _esperaDoRastro -= delta;
			else _rastro = Math.Max(_rastro - QuedaDoRastro * delta, Enchimento);
		}
		// (o relogio se desliga sozinho no quadro em que o palha alcanca a barra e nao ha halo: este e o ultimo redesenho dele)
		SetProcess(Acesa || TemPalha);
		QueueRedraw();
	}

	public override void _Draw()
	{
		DesenhosDeTeste++;
		HaloDeTeste = 0f;
		if (_jeito == Jeito.Ki) DesenharOKi();
		else DesenharACorrida();
	}

	// =====================================================================
	// A VIDA, O VIGOR E A NUTRICAO -- o paralelogramo que enche da esquerda
	// =====================================================================
	/// <summary>O quanto o topo da barra anda pra direita.</summary>
	private float Desvio => Size.Y * Inclinacao;

	private bool TemTraco => _limiar > 0 && _limiar < 1;

	/// <summary>
	/// UM PONTO DO MIOLO (a parte que enche, dentro da moldura): `r` e a razao do comprimento e `t` a da altura (0 em cima, 1 embaixo).
	/// As duas pontas tem a mesma inclinacao, entao a mesma razao cai mais a direita em cima do que embaixo.
	/// </summary>
	private Vector2 NoMiolo(double r, float t)
	{
		float y = Borda + t * (Size.Y - 2 * Borda);
		float esquerda = Desvio * (1 - y / Size.Y) + Borda;
		return new Vector2(esquerda + (float)r * (Size.X - Desvio - 2 * Borda), y);
	}

	/// <summary>O pedaco do miolo entre duas razoes do comprimento, e entre duas fracoes da altura.</summary>
	private Vector2[] Miolo(double de, double ate, float cima = 0f, float baixo = 1f) =>
		[NoMiolo(de, cima), NoMiolo(ate, cima), NoMiolo(ate, baixo), NoMiolo(de, baixo)];

	/// <summary>
	/// Pinta um quadrilatero com um degrade da esquerda pra direita. O poligono nao tem antisserrilhado, e as pontas sao diagonais: um
	/// fio de 1 px em cada ponta as alisa (o truque da chapa do botao, `EstiloDeBotao`).
	/// </summary>
	private void Chapa(Vector2[] p, Color esquerda, Color direita)
	{
		DrawPolygon(p, [esquerda, direita, direita, esquerda]);
		DrawLine(p[0], p[3], esquerda, 1f, true);
		DrawLine(p[1], p[2], direita, 1f, true);
	}

	private void DesenharACorrida()
	{
		float w = Size.X, h = Size.Y, d = Desvio;
		Chapa([new(d, 0), new(w, 0), new(w - d, h), new(0, h)], Tema.TrilhoDeLuta, Tema.TrilhoDeLuta);

		double cheio = Enchimento;
		// O PALHA: de onde a barra esta ate onde ela estava. Por baixo do que enche, pra a emenda nao aparecer.
		if (TemPalha) Chapa(Miolo(cheio, _rastro), Tema.VidaPerdida, Tema.VidaPerdida);
		if (cheio > 0)
		{
			// O DEGRADE E DO COMPRIMENTO INTEIRO, e nao do pedaco cheio: a barra pela metade mostra a metade escura dele.
			Chapa(Miolo(0, cheio), _cor, _cor.Lerp(_clara, (float)cheio));
			// o brilho: o terco de cima mais claro, o "vidro" da barra da foto
			DrawColoredPolygon(Miolo(0, cheio, 0f, 0.36f), new Color(1, 1, 1, 0.3f));
		}

		// O TRACO DO LIMIAR, de alto a baixo da barra e paralelo as pontas: na linha do meio ele cai na razao exata.
		if (TemTraco)
		{
			float x = NoMiolo(_limiar, 0.5f).X;
			DrawColoredPolygon([new(x + d / 2 - 1, 0), new(x + d / 2 + 1, 0), new(x - d / 2 + 1, h), new(x - d / 2 - 1, h)], new Color(1, 1, 1, 0.92f));
		}
	}

	// =====================================================================
	// O KI -- cinco gomos, o halo e o roxo
	// =====================================================================
	private float LarguraDoGomo => (Size.X - (Gomos - 1) * VaoDoGomo) / Gomos;

	private void DesenharOKi()
	{
		float lg = LarguraDoGomo, h = Size.Y;
		double cheio = Enchimento, coberto = Cobertura;
		if (Acesa) HaloDeTeste = 0.35f + 0.65f * (0.5f + 0.5f * (float)Math.Sin(_fase));

		for (int i = 0; i < Gomos; i++)
		{
			float x = i * (lg + VaoDoGomo);
			float doGomo = (float)Math.Clamp(cheio * Gomos - i, 0, 1), roxo = (float)Math.Clamp(coberto * Gomos - i, 0, 1);

			if (doGomo < 1f)
			{
				// O GOMO QUE AINDA NAO FECHOU: o traco escuro, e o fio amarelo por cima dele ate onde o Ki chegou.
				float y0 = h / 2 - 2, y1 = h / 2 + 2;
				Chapa([new(x + 3, y0), new(x + lg - 1, y0), new(x + lg - 3, y1), new(x + 1, y1)], Tema.TrilhoDeLuta, Tema.TrilhoDeLuta);
				if (doGomo > 0)
				{
					float ate = x + 1 + doGomo * (lg - 4);
					Chapa([new(x + 3, y0), new(ate + 2, y0), new(ate, y1), new(x + 1, y1)], _cor, _cor);
				}
				continue;
			}

			// O HALO, por fora da capsula e por baixo dela: tres aneis cada vez mais largos e mais fracos. So ele pulsa -- o corpo da
			// capsula fica da mesma cor, e quem mede a cor da barra na foto nao ve o pulso.
			if (HaloDeTeste > 0)
			{
				Color luz = roxo > 0.5f ? Tema.KiAlemDoTanque : _cor;
				for (int anel = 3; anel >= 1; anel--)
					DrawColoredPolygon(Capsula(x - 1.5f * anel, -1.5f * anel, lg + 3f * anel, h + 3f * anel, float.MaxValue), new Color(luz, HaloDeTeste * 0.42f / anel));
			}

			Gomo(x, lg, h, 1f, _cor, _clara);
			// O ROXO COBRE DA ESQUERDA: a mesma capsula, cortada onde a cobertura chegou.
			if (roxo > 0) Gomo(x, lg, h, roxo, Tema.KiAlemDoTanque, Tema.KiAlemDoTanqueFundo);
			DrawLine(new Vector2(x + h / 2, 2.5f), new Vector2(x + lg - h / 2, 2.5f), new Color(1, 1, 1, 0.5f), 1f, true);
		}
	}

	/// <summary>Um gomo cheio: a capsula de fora e o miolo mais fundo (a capsula amarela da foto), os dois cortados em `ate` (0..1 da largura).</summary>
	private void Gomo(float x, float lg, float h, float ate, Color fora, Color miolo)
	{
		float corte = x + ate * lg;
		// MENOS DE UM PIXEL NAO SE DESENHA: a fatia seria um poligono sem area, que o motor recusa com uma linha de erro por quadro.
		if (corte - x < 1f) return;
		Vector2[] capsula = Capsula(x, 0, lg, h, corte);
		DrawColoredPolygon(capsula, fora);
		DrawPolyline([.. capsula, capsula[0]], fora, 1f, true);
		if (corte - (x + RecuoDoMiolo) >= 1f)
			DrawColoredPolygon(Capsula(x + RecuoDoMiolo, RecuoDoMioloEmCima, lg - 2 * RecuoDoMiolo, h - 2 * RecuoDoMioloEmCima, corte), miolo);
	}

	/// <summary>
	/// O contorno de uma capsula (retangulo de pontas redondas) deitada, so ate a coluna `corte` (alem da ponta direita = inteira). O corte e
	/// uma reta de cima a baixo: cada lado do contorno que a atravessa ganha um ponto nela (Sutherland-Hodgman), e o que sobra e convexo.
	/// </summary>
	private static Vector2[] Capsula(float x, float y, float largura, float altura, float corte)
	{
		const int Passos = 8;
		float r = altura / 2;
		var inteira = new Vector2[2 * (Passos + 1)];
		for (int i = 0; i <= Passos; i++)
		{
			// a ponta ESQUERDA, de baixo pra cima pela esquerda; a DIREITA e o espelho dela, de cima pra baixo pela direita
			float a = Mathf.Pi / 2 + Mathf.Pi * i / Passos;
			inteira[i] = new Vector2(x + r + r * Mathf.Cos(a), y + r + r * Mathf.Sin(a));
			inteira[Passos + 1 + i] = new Vector2(x + largura - r - r * Mathf.Cos(a), y + r - r * Mathf.Sin(a));
		}
		if (corte >= x + largura) return inteira;

		var cortada = new List<Vector2>(inteira.Length + 2);
		for (int i = 0; i < inteira.Length; i++)
		{
			Vector2 a = inteira[i], b = inteira[(i + 1) % inteira.Length];
			bool fica = a.X <= corte;
			if (fica) cortada.Add(a);
			if (fica != (b.X <= corte)) cortada.Add(a.Lerp(b, (corte - a.X) / (b.X - a.X)));
		}
		return [.. cortada];
	}
}
