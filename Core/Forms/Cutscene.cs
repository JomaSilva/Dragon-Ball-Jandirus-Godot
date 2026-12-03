namespace Jandirus.Core.Forms;

/// <summary>
/// A CUTSCENE DA PRIMEIRA VEZ (2026-11-16, o pedido 236) -- o dono: *"melhore as cinematicas das transformaçoes quando se transforma pela
/// primeira vez, com jogos de cameras, efeitos de proximidade, colocando aquelas 2 barras pretas no topo da tela pra parecer uma cutscene
/// mesmo etc."*
///
/// TRES RESPOSTAS DELE, perguntado antes de uma linha ser escrita:
///   * QUEM VE: *"Só de quem transforma"* -- as faixas e a camera sao da tela de quem vira; quem esta perto continua vendo a cena no mundo,
///     com a propria camera livre pra andar e lutar;
///   * COMO A CAMERA ANDA: *"Cortes secos, em degraus"* -- o zoom deste jogo e INTEIRO (o quebrado cintila na arte de pixel, queixa antiga
///     dele: ver `World.EfeitosDaAltura`), entao a camera CORTA de um enquadre pro outro, como corte de anime, e o que desliza e so o
///     deslocamento dela, sem mudar o zoom;
///   * e a esfera de cores invertidas das linhas Legendary -- ver <see cref="EsferaInvertida"/>.
///
/// ============================ O PLANO SAI DO ROTEIRO, E NAO DE CINQUENTA LISTAS ============================
/// Sao mais de cinquenta estreias, e escrever os cortes de cada uma a mao seria o `proc` por cena do DM de volta. Aqui o diretor e um so:
/// ele le os beats que a cena ja tem e corta NELES -- o anel de choque e a chama pedem a camera aberta (o que acontece e no chao em volta),
/// o cabelo piscando pede o rosto, o tremor alterna perto e rosto --, fecha no rosto um instante antes da virada e ABRE na virada, que e o
/// estouro. Cena nova ganha a camera sem ninguem escrever nada; cena que muda de ritmo leva os cortes junto.
///
/// SO O CLIENTE LE ISTO: o servidor so pergunta ao roteiro por quanto tempo o corpo fica preso (`Cinematica.SegundosPreso`), e nada aqui
/// mexe nisso. Mora no Core porque e conta pura -- a bancada a confere sem tela.
/// (2026-11-30, o pedido 269) UMA COISA DAQUI O SERVIDOR DIZ: a frase do gesto ignorado (<see cref="AvisoDoGestoIgnorado"/>).
/// ==========================================================================================================
/// </summary>
public static class Cutscene
{
	/// <summary>
	/// OS ENQUADRES -- cada um e um zoom INTEIRO medido do zoom que o jogador escolheu (<see cref="Zoom"/>). `Normal` e a camera dele, e e
	/// o ultimo plano de toda cena: a camera volta enquanto as faixas saem.
	/// </summary>
	public enum Enquadre : byte
	{
		/// <summary>A camera do jogador, como ele a deixou.</summary>
		Normal = 0,

		/// <summary>Um degrau mais perto: o corpo inteiro, com o chao em volta.</summary>
		Perto = 1,

		/// <summary>Dois degraus: o corpo enche o meio da tela -- o cabelo piscando, a forma chegando.</summary>
		Rosto = 2,

		/// <summary>Tres degraus, o mais fechado: o instante antes da virada.</summary>
		Colado = 3,

		/// <summary>Um degrau mais LONGE (nunca abaixo do piso do jogador): o anel, os feixes, o raio, o estouro da virada.</summary>
		Aberto = 4,
	}

	/// <summary>
	/// UM PLANO: a partir do segundo <paramref name="Em"/> da cena a camera esta neste enquadre, e o deslocamento dela (px do mundo, a
	/// partir do corpo) desliza de (<paramref name="DeX"/>, <paramref name="DeY"/>) ate (<paramref name="AteX"/>, <paramref name="AteY"/>)
	/// em <paramref name="Desliza"/> segundos e para la. Vale ate o plano seguinte.
	/// </summary>
	public readonly record struct Plano(double Em, Enquadre Enquadre, float DeX, float DeY, float AteX, float AteY, double Desliza);

	/// <summary>A altura de cada faixa preta, em px da tela de 720 -- a mesma da cena de chegada de chefe (`CenaDaChegada`).</summary>
	public const float AlturaDaFaixa = 92f;

	/// <summary>
	/// Quanto as faixas levam pra entrar e pra sair (s) -- os tempos da cena de chegada de chefe. A saida e tambem quanto antes do fim a
	/// camera volta ao normal. (A estreia mais curta do catalogo tem 4,6 s: as duas cabem inteiras em todas.)
	/// </summary>
	public const double FaixasEntram = 0.6, FaixasSaem = 0.9;

	/// <summary>Nenhum plano dura menos que isto (s): corte mais rapido que isso e estrobo, e nao camera.</summary>
	public const double PlanoMinimo = 1.6;

	/// <summary>
	/// ...e, ANTES DA VIRADA, um vao comprido entre dois beats (o SSJ3 tem um de 9 s) ganha um corte sozinho a cada tanto destes: nenhum
	/// plano de la passa de <see cref="PlanoMaximo"/> + <see cref="PlanoMinimo"/> (7,1 s). Depois da virada o plano aberto vai ate a
	/// camera voltar, sem corte no meio.
	/// </summary>
	public const double PlanoMaximo = 5.5;

	/// <summary>Quanto antes da virada a camera fecha no rosto (s).</summary>
	public const double TensaoAntesDaVirada = 1.4;

	/// <summary>
	/// O plano aberto da virada so entra se durar ao menos isto antes de a camera voltar (s): numa cena que acaba logo depois da virada, a
	/// camera volta pro normal na propria virada -- que ja e abrir, pra quem estava colado no rosto.
	/// </summary>
	public const double MinimoDoEstouro = 0.8;

	/// <summary>Cena com menos que isto entre o comeco e a virada (os surtos de poucos segundos) so tem dois cortes: o rosto e o estouro.</summary>
	public const double CenaComprida = 6.0;

	/// <summary>Um deslize nao dura mais que isto (s): depois a camera fica parada no fim dele ate o corte.</summary>
	public const double DeslizeMaximo = 4.0;

	/// <summary>O zoom mais fechado que a cutscene usa, qualquer que seja o do jogador.</summary>
	public const int TetoDoZoom = 8;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--diagcutscene`): a cutscene abre em toda cena de forma, e nao so na da primeira vez -- o pedido lido sem
	/// o "pela primeira vez". Lido pelo <see cref="Vale"/>. Falso em jogo, sempre.
	/// </summary>
	public static bool EmTodaCenaDeTeste;

	/// <summary>
	/// ESTA TRANSFORMACAO E A DA PRIMEIRA VEZ? O degrau que o servidor mandou e a ESTREIA -- menos na linha do Oozaru, cuja cena e a propria
	/// transformacao e toca igual toda vez (`Cinematicas.Degrau`: o degrau dela e sempre `Estreia`, e o fio nao diz qual foi a primeira).
	/// </summary>
	public static bool Vale(FormaDef? d, DegrauDeCena degrau) =>
		d != null && (EmTodaCenaDeTeste ? degrau != DegrauDeCena.Nenhuma : degrau == DegrauDeCena.Estreia && d.Linha != LinhaDeForma.Oozaru);

	/// <summary>
	/// O ZOOM INTEIRO DE UM ENQUADRE, medido do zoom do jogador (<paramref name="cheio"/>). O aberto nunca passa do
	/// <paramref name="piso"/> dele (ver mais longe que o outro e vantagem: e o piso do menu), e o fechado para no <see cref="TetoDoZoom"/>.
	/// </summary>
	public static int Zoom(Enquadre e, int cheio, int piso)
	{
		int z = e switch
		{
			Enquadre.Perto => cheio + 1,
			Enquadre.Rosto => cheio + 2,
			Enquadre.Colado => cheio + 3,
			Enquadre.Aberto => Math.Max(Math.Min(piso, cheio), cheio - 1),
			_ => cheio,
		};
		return Math.Min(z, TetoDoZoom);
	}

	/// <summary>
	/// QUANTO DAS FAIXAS ESTA NA TELA no segundo <paramref name="t"/> da cena, de 0 a 1: entram quando a cutscene comeca
	/// (<paramref name="comeca"/>: o zero, ou o fim do preludio do SSJ2), ficam, e saem terminando no fim da cena. Antes do comeco e
	/// depois do fim a conta da negativo, e o corte em zero e a resposta.
	/// </summary>
	public static float Faixas(double t, double comeca, double fim) =>
		(float)Math.Clamp(Math.Min((t - comeca) / FaixasEntram, (fim - t) / FaixasSaem), 0, 1);

	/// <summary>
	/// (2026-11-30, o pedido 269) A FRASE DO GESTO DE FORMA IGNORADO NO MEIO DA CENA -- a que o servidor diz a quem apertou o C duplo, a
	/// tecla de forma ou o X com a transformacao em curso (o pedido 268, `GameServer.IgnoradoPelaTransformacao`: uma vez por cena, em
	/// toda cena de forma). MORA AQUI PORQUE AS DUAS PONTAS A LEEM: o servidor a diz, e a cutscene da primeira vez -- que tira o chat da
	/// tela -- a reconhece na chegada e a escreve na propria cena (`Transformacao.Cutscene.cs`). O dono, perguntado o que fazer com a
	/// frase na estreia, onde ela so era lida quando a cena acabava: *"Mostrar na cena"*.
	/// </summary>
	public const string AvisoDoGestoIgnorado = "a transformação ainda não terminou.";

	/// <summary>
	/// Quanto a frase fica na cena, e quanto desse tempo ela leva pra entrar e pra sair (s) -- segundos de TELA ACESA: o relogio dela nao
	/// anda enquanto a camada das faixas esta apagada (o preludio do SSJ2 apaga toda camada de tela).
	/// </summary>
	public const double AvisoNaCena = 4.0, AvisoEntra = 0.2, AvisoSai = 0.6;

	/// <summary>
	/// QUANTO DA FRASE ESTA NA TELA, de 0 a 1, <paramref name="ha"/> segundos de tela acesa depois de ela chegar: entra, fica e sai,
	/// terminando em <see cref="AvisoNaCena"/>. Depois do fim a conta da negativo, e o corte em zero e a resposta.
	/// </summary>
	public static float OpacidadeDoAviso(double ha) =>
		(float)Math.Clamp(Math.Min(ha / AvisoEntra, (AvisoNaCena - ha) / AvisoSai), 0, 1);

	/// <summary>O que pede a camera ABERTA: o que acontece e no chao e no ceu em volta do corpo.</summary>
	private const Efeito DoMundo = Efeito.AnelDeChoque | Efeito.FeixesNoChao | Efeito.DescargaNoCeu | Efeito.AuraGrande | Efeito.ColunaDeLuz
								   | Efeito.SombraNoBranco | Efeito.Galaxia | Efeito.FogoEmVolta | Efeito.LuzDaFusao;

	/// <summary>O que pede o ROSTO: o que acontece e no corpo.</summary>
	private const Efeito DoCorpo = Efeito.PiscaCabelo | Efeito.VesteDegrau | Efeito.Passagem | Efeito.SilhuetaDoCorpo | Efeito.BanhoDeCor;

	private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Cinematica, Plano[]> _planos = new();

	/// <summary>OS PLANOS DESTA CENA, em ordem de tempo. Montados uma vez por cena (as cenas sao objetos de vida longa do Core).</summary>
	public static Plano[] Planos(Cinematica cena) => _planos.GetValue(cena, Montar);

	/// <summary>O plano em vigor no segundo <paramref name="t"/>, ou nulo antes do primeiro (o preludio do SSJ2).</summary>
	public static Plano? PlanoEm(Plano[] planos, double t)
	{
		Plano? achado = null;
		foreach (Plano p in planos)
		{
			if (p.Em > t) break;
			achado = p;
		}
		return achado;
	}

	/// <summary>Onde o deslocamento da camera esta no segundo <paramref name="t"/> deste plano (px do mundo, a partir do corpo).</summary>
	public static (float X, float Y) Deslocamento(Plano p, double t)
	{
		double f = p.Desliza <= 0 ? 1 : Math.Clamp((t - p.Em) / p.Desliza, 0, 1);
		return ((float)(p.DeX + (p.AteX - p.DeX) * f), (float)(p.DeY + (p.AteY - p.DeY) * f));
	}

	private static Plano[] Montar(Cinematica c)
	{
		// (toda cena de forma tem UMA virada, e a cena dura ao menos um segundo alem dela: a bancada do roteiro cobra as duas coisas)
		double comeca = c.PreludioNaFrente, fim = c.Segundos, virada = c.SegundosAteAVirada;
		double volta = fim - FaixasSaem;
		var cortes = new List<(double Em, Enquadre E)>();

		if (virada - comeca < CenaComprida)
		{
			// O SURTO: o rosto ate a virada
			cortes.Add((comeca, Enquadre.Rosto));
		}
		else
		{
			cortes.Add((comeca, Enquadre.Perto));
			double tensao = virada - TensaoAntesDaVirada;
			foreach (Beat b in c.Beats)
			{
				if (b.Em <= comeca || b.Em > tensao - PlanoMinimo) continue;
				Encher(cortes, b.Em);
				if (b.Em - cortes[^1].Em < PlanoMinimo) continue;
				cortes.Add((b.Em, Outro(DoBeat(b.Faz, cortes[^1].E), cortes[^1].E)));
			}
			Encher(cortes, tensao);
			cortes.Add((tensao, Enquadre.Colado));
		}

		// A VIRADA ABRE -- o estouro --, e a camera volta ao normal quando as faixas comecam a sair
		if (volta - virada >= MinimoDoEstouro)
		{
			cortes.Add((virada, Enquadre.Aberto));
			cortes.Add((volta, Enquadre.Normal));
		}
		else cortes.Add((virada, Enquadre.Normal));

		var planos = new Plano[cortes.Count];
		int pertos = 0;
		for (int i = 0; i < cortes.Count; i++)
		{
			double dura = (i + 1 < cortes.Count ? cortes[i + 1].Em : fim) - cortes[i].Em;
			planos[i] = Deslizando(cortes[i].Em, cortes[i].E, cortes[i].E == Enquadre.Perto ? pertos++ : 0, Math.Min(dura, DeslizeMaximo));
		}
		return planos;
	}

	/// <summary>O vao ate <paramref name="ate"/> e comprido demais pra um plano so: a camera corta sozinha no meio dele.</summary>
	private static void Encher(List<(double Em, Enquadre E)> cortes, double ate)
	{
		while (ate - cortes[^1].Em > PlanoMaximo + PlanoMinimo)
			cortes.Add((cortes[^1].Em + PlanoMaximo, Outro(Enquadre.Perto, cortes[^1].E)));
	}

	/// <summary>O enquadre que o beat pede; so com tremor (ou so com fala), o que alterna com o plano de antes.</summary>
	private static Enquadre DoBeat(Efeito faz, Enquadre antes) =>
		(faz & DoMundo) != 0 ? Enquadre.Aberto
		: (faz & DoCorpo) != 0 ? Enquadre.Rosto
		: antes == Enquadre.Perto ? Enquadre.Rosto : Enquadre.Perto;

	/// <summary>TODO CORTE MUDA O ENQUADRE: pedido o mesmo do plano de antes, sai o vizinho dele.</summary>
	private static Enquadre Outro(Enquadre pedido, Enquadre antes) =>
		pedido != antes ? pedido : antes == Enquadre.Perto ? Enquadre.Rosto : Enquadre.Perto;

	/// <summary>
	/// O DESLIZE DE CADA ENQUADRE (px do mundo; o zero e o meio do corpo, e pra cima e negativo): perto, a camera anda de lado, um plano
	/// pra cada lado (<paramref name="vez"/> conta os planos de perto da cena); no rosto, sobe do peito a cabeca; o primeiro plano de perto
	/// -- o que abre toda cena comprida -- sobe dos pes. Colado, aberto e normal ficam parados.
	/// </summary>
	private static Plano Deslizando(double em, Enquadre e, int vez, double dura) => e switch
	{
		Enquadre.Perto when vez == 0 => new(em, e, 0, 8, 0, -2, dura),
		Enquadre.Perto => vez % 2 == 1 ? new(em, e, -4, -1, 4, -1, dura) : new(em, e, 4, -1, -4, -1, dura),
		Enquadre.Rosto => new(em, e, 0, -2, 0, -6, dura),
		Enquadre.Colado => new(em, e, 0, -6, 0, -6, 0),
		_ => new(em, e, 0, 0, 0, 0, 0),
	};
}

/// <summary>
/// A ESFERA DE CORES INVERTIDAS DA ESTREIA LENDARIA (2026-11-16, o pedido 236) -- o dono, com uma imagem (um penhasco ao por do sol, e no
/// meio um circulo grande de borda escura com a paisagem em negativo dentro): *"nas transformaçoes de LSSJ faça uma esfera de shaders (todos
/// q estao no local veem isso) q se expande, e tudo dessa esfera fica com as cores invertidas, e dps outra esfera pulsa fazendo as cores
/// voltarem, e fica nessa ate o fim da cinematica ao qual as cores ficam normais, sendo so um efeito da primeira vez q transforma"*.
/// Perguntado em quais formas: *"Legendary e Legendary Primal"*.
///
/// UM CICLO: a esfera nasce no corpo e cresce ate o raio cheio -- dentro dela as cores estao invertidas --, fica, e uma SEGUNDA esfera
/// pulsa do corpo pra fora devolvendo as cores; quando a segunda alcanca a primeira, as duas somem e o mundo esta normal. E de novo.
///
/// O RELOGIO E O DA CENA, ANCORADO NA VIRADA: a esfera nasce com o primeiro anel de choque (`Cinematicas.EstreiaLendaria`), os ciclos
/// se repetem inteiros ate a virada, e NA VIRADA nasce a ultima esfera -- o estouro da transformacao --, cuja volta termina
/// <see cref="FolgaDoFim"/> antes do fim da cena: *"ate o fim da cinematica ao qual as cores ficam normais"*.
///
/// E DO MUNDO: o centro e o corpo e o raio e em tiles, entao quem esta perto ve a esfera passar por cima dele, e quem esta longe a ve de
/// fora. Quem desenha e o tocador (`Transformacao.Cutscene.cs`), em toda tela que tem a cena.
/// </summary>
public static class EsferaInvertida
{
	/// <summary>O raio cheio da esfera, em tiles: cobre a tela de quem vira ate no plano aberto (meia diagonal de 11,5 tiles no zoom 2).</summary>
	public const float RaioEmTiles = 12f;

	/// <summary>A grossura do aro escuro de cada esfera, em tiles.</summary>
	public const float AroEmTiles = 0.3f;

	/// <summary>Quanto a esfera leva pra crescer ate o raio cheio, e quanto a segunda leva pra pulsar ate ela (s).</summary>
	public const double Expande = 1.1, Pulsa = 0.45;

	/// <summary>Num ciclo cheio: quanto o mundo fica invertido, e quanto fica normal antes da esfera seguinte (s).</summary>
	public const double FicaInvertida = 1.3, FicaNormal = 0.8;

	/// <summary>O ciclo cheio.</summary>
	public const double CicloCheio = Expande + FicaInvertida + Pulsa + FicaNormal;

	/// <summary>O menor ciclo que ainda se le como ciclo: abaixo dele nao cabe um antes da virada.</summary>
	public const double CicloMinimo = Expande + 0.35 + Pulsa + 0.25;

	/// <summary>A ultima volta termina isto antes do fim da cena (s): o ultimo quadro dela ja e do mundo normal.</summary>
	public const double FolgaDoFim = 0.25;

	/// <summary>
	/// UM CICLO: a esfera nasce em <paramref name="Comeca"/> e cresce por <paramref name="Expande"/> segundos; a segunda nasce em
	/// <paramref name="Volta"/> e pulsa por <paramref name="Pulsa"/>. Os tempos sao segundos da cena.
	/// </summary>
	public readonly record struct Ciclo(double Comeca, double Expande, double Volta, double Pulsa)
	{
		/// <summary>O instante em que a segunda esfera alcanca a primeira e as cores estao de volta.</summary>
		public double Acaba => Volta + Pulsa;
	}

	/// <summary>
	/// AS DUAS FRENTES NUM INSTANTE, em fracao do raio cheio: as cores estao invertidas entre a <paramref name="DeDentro"/> (a esfera que
	/// devolve) e a <paramref name="DeFora"/> (a que inverte). Zero nas duas = nenhuma esfera no ar.
	/// </summary>
	public readonly record struct Frentes(float DeFora, float DeDentro)
	{
		/// <summary>Ha esfera no ar?</summary>
		public bool Acesa => DeFora > 0f;
	}

	/// <summary>
	/// OS CICLOS DE UMA CENA: a esfera nasce em <paramref name="nasce"/>, a cena vira em <paramref name="virada"/> e acaba em
	/// <paramref name="fim"/> (segundos da cena). Ver o cabecalho da classe.
	/// </summary>
	public static Ciclo[] Ciclos(double nasce, double virada, double fim)
	{
		double ultimo = fim - FolgaDoFim;
		if (ultimo - nasce < 0.2) return [];
		var ciclos = new List<Ciclo>();
		bool temVirada = virada > nasce && virada < ultimo;
		double subida = (temVirada ? virada : ultimo) - nasce;
		int n = (int)Math.Floor(subida / CicloCheio);
		if (n == 0 && subida >= CicloMinimo) n = 1;

		if (!temVirada)
		{
			// SEM VIRADA PELA FRENTE: os ciclos enchem a janela, e o ultimo fecha no fim dela
			n = Math.Max(1, n);
			double passo = subida / n;
			for (int i = 0; i < n; i++) ciclos.Add(Um(nasce + i * passo, passo, comDescanso: i + 1 < n));
			return [.. ciclos];
		}

		if (n == 0)
		{
			// NAO CABE UM CICLO ANTES DA VIRADA: uma esfera so, do nascimento ao fim
			ciclos.Add(Um(nasce, ultimo - nasce, comDescanso: false));
			return [.. ciclos];
		}

		double periodo = subida / n;
		for (int i = 0; i < n; i++) ciclos.Add(Um(nasce + i * periodo, periodo, comDescanso: true));
		ciclos.Add(Um(virada, ultimo - virada, comDescanso: false));
		return [.. ciclos];
	}

	/// <summary>
	/// Um ciclo que ocupa <paramref name="janela"/> segundos: com descanso, a sobra se divide entre o invertido e o normal na proporcao do
	/// ciclo cheio; sem, a volta termina no fim da janela -- e numa janela menor que as duas esferas, as duas encolhem juntas.
	/// </summary>
	private static Ciclo Um(double comeca, double janela, bool comDescanso)
	{
		double fixo = Expande + Pulsa;
		if (janela < fixo)
		{
			double k = janela / fixo;
			return new Ciclo(comeca, Expande * k, comeca + Expande * k, Pulsa * k);
		}
		double sobra = janela - fixo;
		double invertida = comDescanso ? sobra * FicaInvertida / (FicaInvertida + FicaNormal) : sobra;
		return new Ciclo(comeca, Expande, comeca + Expande + invertida, Pulsa);
	}

	/// <summary>As duas frentes no segundo <paramref name="t"/> da cena.</summary>
	public static Frentes Em(Ciclo[] ciclos, double t)
	{
		Ciclo? atual = null;
		foreach (Ciclo c in ciclos)
		{
			if (c.Comeca > t) break;
			atual = c;
		}
		if (atual is not { } a || t >= a.Acaba) return default;
		float fora = Suave((t - a.Comeca) / a.Expande);
		float dentro = t >= a.Volta ? Suave((t - a.Volta) / a.Pulsa) : 0f;
		return new Frentes(fora, dentro);
	}

	/// <summary>Sai depressa e chega devagar: a frente de uma onda que perde folego.</summary>
	private static float Suave(double x)
	{
		double c = Math.Clamp(x, 0, 1);
		return (float)(1 - (1 - c) * (1 - c));
	}
}
