using Godot;
using Jandirus.Net;
using Jandirus.Server;
using Tarefa = System.Threading.Tasks.Task;

namespace Jandirus.Client;

/// <summary>
/// O OUVIDO DA `--diagdiagrama`: conta os erros de TRIANGULACAO que o motor loga (um poligono que o `DrawPolygon` nao consegue partir
/// em triangulos). E um `Logger` do Godot pelo mesmo motivo do `EscutaDoInvolucro`: o erro do motor nao chega ao C# como excecao, so e
/// impresso. O motor chama isto de qualquer thread, entao as contas sao atomicas e nada aqui toca em node.
/// </summary>
public partial class OuvidoDoDiagrama : Logger
{
	private int _triangulacoes, _outros;

	/// <summary>Quantos erros de triangulacao (poligono degenerado) o motor ja logou desde que o ouvido entrou.</summary>
	public int Triangulacoes => Volatile.Read(ref _triangulacoes);

	/// <summary>Quantos erros de outra natureza -- a bancada so os relata.</summary>
	public int Outros => Volatile.Read(ref _outros);

	/// <summary>O primeiro erro de outra natureza, pro relatorio dizer qual foi.</summary>
	public string PrimeiroOutro = "";

	public override void _LogError(string function, string file, int line, string code, string rationale,
		bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
	{
		string texto = code + " " + rationale;
		if (texto.Contains("triangulat", StringComparison.OrdinalIgnoreCase)) Interlocked.Increment(ref _triangulacoes);
		else if (errorType != 1 && Interlocked.Increment(ref _outros) == 1) PrimeiroOutro = texto.Trim();   // 1 = aviso
	}
}

/// <summary>
/// O ROBO DO DIAGRAMA DE ATRIBUTOS (`--diagdiagrama`, o pedido 278, 2026-12-01). O dono, com a foto de um radar de jogo de luta: *"ia
/// pedir tb pra no menu P onde mostra os stats, trocar por esse diagrama q to mandando na imagem, pra cada stats do jogo, assim ficando
/// visivel os melhores e piores stats do personagem"*.
///
/// MEDE o `DiagramaDeAtributos` do cartao "Atributos" da aba Stats, por grupos:
///   E.  a estrutura: o diagrama no cartao, os oito eixos na ordem da roda, nenhuma barra de atributo, a linha da Forca de Vontade e a
///       nota depois dele, o texto e a cor de cada valor (a regra de alto/medio/baixo REFEITA aqui) e a plaqueta de cada eixo;
///   G.  a geometria pelas portas, contra a FICHA e contra as medidas escritas AQUI (raio 88, altura 262, folga 10): fracoes, sentido
///       horario, plaquetas do lado de fora, sem encostar e do tamanho da letra;
///   P.  o desenho na FOTO do quadro, com o menu aberto: as pontas laranja, o maior no contorno, o disco e os aros, o preto, o leque
///       mais fechado na beira, a borda acesa, os raios e a grade, e a plaqueta (fundo, letras e cantos);
///   C.  o comportamento: a roda do mouse em cima do diagrama (e de uma plaqueta) rola a pagina (regressao), e parado ele nao se redesenha;
///   S.  diagramas SOLTOS, montados aqui numa camada acima de tudo (numa COLUNA de largura dada, como o pai da pagina), com perfis que a
///       ficha nao da: o conhecido, o zerado, o estreito (o pai pede menos que a LARGURA MINIMA, 284), o meio-termo, o largo, a letra
///       que cresce, o NaN, o negativo, o tamanho escrito abaixo do minimo e o raio sem piso -- e o ouvido do motor, que tem de ficar
///       calado. A S10 volta a PAGINA, com o menu na janela MINIMA: e la que o cartao fica no mais estreito que o jogo deixa.
/// Regua declarada e nao medida sai FALHA ("SEM MEDIDA") no veredito, e nunca verde. O veredito e a ULTIMA linha.
///
/// NADA DE CONSTANTE DA PRODUCAO LIDA: todo ponto de amostra sai da porta `PontoNaTelaDeTeste(i, fracao)` (e dos vetores entre pontos),
/// as fracoes esperadas saem da FICHA (`cli.Atributos`) com a conta refeita aqui, e as medidas e cores que o desenho tem de ter estao
/// escritas neste arquivo, com o porque. Antes de ler um pixel, o ponto e conferido: dentro da area lida e fora de toda plaqueta.
///
/// AS FOTOS (o dono as olha): `user://ddiagrama-1-stats.png` (o quadro inteiro, menu P aberto na Stats, SEM enfeite de bancada) e
/// `user://ddiagrama-1-stats-diagrama.png` (o cartao "Atributos" ampliado 3x, vizinho mais proximo); `ddiagrama-2-NOME.png` (e o
/// `-diagrama`) pros soltos. As fotos que se MEDEM saem com o HUD e o chat escondidos (o chat cruzava o menu na foto de hoje).
///
///     Godot --path . --janela --resolution 1280x720 --host --rede PORTA --horateste 0.5 --semfauna --diagdiagrama --raca Saiyan
///         --conta bancada_ddiagrama_cn --nome Radarista
/// </summary>
public partial class RoboDoDiagrama : Node
{
	private const string P = "[ddiagrama] ";

	// ===================== AS MEDIDAS QUE O DESENHO TEM DE TER (escritas aqui, nao lidas da producao) =====================
	/// <summary>O raio na janela de fabrica do menu (760 x 580): o cartao tem ~340 px de miolo, e 340 / 2 - 82 = 88, o teto.</summary>
	private const float RaioDaPagina = 88f;

	/// <summary>A altura do controle, e a largura dele na janela de fabrica: o miolo do cartao, 340 = 2 x (88 + 82), a que da o raio 88.</summary>
	private const float Altura = 262f, LarguraDaPagina = 340f;

	/// <summary>
	/// O raio encolhe com a largura: metade dela menos 82 (o lugar das plaquetas dos lados), ate 88 -- SEM piso. Quem segura o raio
	/// embaixo e a LARGURA MINIMA do controle, 284 = 2 x (60 + 82): o motor nao deixa um `Control` menor que o minimo dele, e com menos
	/// que isso a plaqueta de cima encostaria nas das diagonais.
	/// </summary>
	private const float FolgaDosLados = 82f, LarguraMinima = 284f, RaioDaLarguraMinima = 60f;

	/// <summary>Da ponta do eixo (fracao 1) ao canto de dentro da plaqueta dele.</summary>
	private const float FolgaDaPlaqueta = 10f;

	/// <summary>Onde o disco termina e o aro azul passa (raio + 12), onde passa o aro claro (+ 15,5) e onde ja e o cartao (+ 19).</summary>
	private const float Aro = 12f, AroClaro = 15.5f, AlemDosAros = 19f;

	/// <summary>Os aneis da grade, em fracao do raio; e as fracoes do MEIO entre eles, onde nao pode haver anel.</summary>
	private static readonly float[] Grade = [0.25f, 0.5f, 0.75f];
	private static readonly float[] EntreOsAneis = [0.375f, 0.625f, 0.875f];

	/// <summary>A plaqueta: 7 px de cada lado da maior letra, 1 em cima e 2 embaixo, e as duas letras 2 px encavaladas (o vao negativo).</summary>
	private const float LadosDaPlaqueta = 14f, CimaEBaixo = 3f, VaoDasLetras = -2f;

	/// <summary>O tamanho da letra das plaquetas.</summary>
	/// <summary>A letra da plaqueta: o nome em 11 px e o valor em 10 (um ponto menor: e o que faz a plaqueta dos lados caber).</summary>
	private const int LetraDoNome = 11, LetraDoValor = 10;

	/// <summary>As cores medidas na foto do dono (2026-12-01): a chapa da plaqueta, a letra do nome e o laranja do valor (o da casa).</summary>
	private static readonly Color CorDaPlaqueta = new("0a1634"), CorDoNome = new("f3e07a"), LaranjaCheio = new("f0a041");

	/// <summary>A folga de uma cor CHAPADA e opaca na foto (o cartao atras do disco, a chapa da plaqueta): por canal, 0,03.</summary>
	private const float FolgaDeCorChapada = 0.03f;

	/// <summary>
	/// O LARANJA FORTE (R - B): o do valor sobre o preto e -0,03 + 0,71 x alfa, e o leque vai de alfa 0,3 no centro (0,19) a 0,72 na
	/// beira (0,49). 0,35 so passa na metade de fora do gomo e na borda -- o brilho sozinho (0,35 de alfa) da 0,17.
	/// </summary>
	private const float LaranjaForte = 0.35f;

	/// <summary>SEM LARANJA (R - B): o leque mais apagado (alfa 0,3) ja da 0,19; o preto, a grade, os raios e o contorno ficam entre -0,05 e 0.</summary>
	private const float AlgumLaranja = 0.1f;

	/// <summary>Os oito atributos, na ordem da roda (horario a partir do topo), com os textos que o jogo escreve.</summary>
	private static readonly string[] Nomes =
		["Ofensiva Física", "Defesa Física", "Velocidade", "Esotérico", "Ofensiva de Ki", "Defesa de Ki", "Técnica", "Perícia de Ki"];

	private static float[] DaFicha(Protocol.AtributosState a) =>
		[a.PhysOff, a.PhysDef, a.Speed, a.Esoteric, a.KiOff, a.KiDef, a.Technique, a.KiSkill];

	/// <summary>
	/// AS REGUAS, todas declaradas aqui: a que nao rodar (a fase dela foi cortada por uma montagem que reprovou) sai FALHA no veredito.
	/// </summary>
	private static readonly (string Id, string Nome)[] Reguas =
	[
		("E1", "o diagrama esta no cartao \"Atributos\", visivel, com 8 eixos nos nomes e na ORDEM da roda"),
		("E2", "nenhuma barra de atributo ficou na aba, e as quatro dos vitais continuam"),
		("E3", "no cartao, logo DEPOIS do diagrama, a linha \"Forca de Vontade\" com o valor da ficha, e depois a nota"),
		("E4", "o valor de cada eixo pela porta do menu e \"v*10   (qualidade)\" pela regra refeita aqui, e o Label esta na cor da qualidade"),
		("E5", "a plaqueta: um PanelContainer com UMA coluna de DOIS Label (o nome em cima, de 11 px; o valor embaixo, de 10), centrados, o nome amarelo"),
		("G1", "a FRACAO de cada eixo e valor / maior da ficha (+-0,001), e a do maior e 1"),
		("G2", "na janela de fabrica do menu: raio 88, altura 262, largura >= 340, e o centro no meio do controle"),
		("G3", "os eixos em sentido HORARIO a partir do topo, de 45 em 45 graus (+-0,5), e a ponta a fracao 1 a um raio do centro (+-0,5 px)"),
		("G4", "as PLAQUETAS: dentro do controle, de fora do raio, sem encostar, do lado do eixo e encostadas na ponta + 10 pelo lado de dentro"),
		("G5", "o TAMANHO da plaqueta e o da letra: a maior + 14 de largura, as duas - 2 + 3 de altura"),
		("P1", "as PONTAS LARANJA na foto: andando no eixo, o ultimo laranja forte cai em fracao x raio (+-3 px), nos 8 eixos"),
		("P2", "o MAIOR ENCOSTA NO CONTORNO (laranja na ponta dele) e o MENOR nao (na ponta dele o contorno claro)"),
		("P3", "o DISCO azul-escuro alem do contorno (raio + 5), o ARO azul em raio + 12 e o aro claro em raio + 15,5"),
		("P4", "o POLIGONO PRETO: dentro do contorno, fora do valor e longe de raio e grade, quase preto"),
		("P5", "o VALOR e mais FECHADO NA BEIRA que no meio"),
		("P6", "a BORDA ACESA: o laranja cheio em cima da borda do valor, um resto de brilho logo fora dela, e nada a 8 px"),
		("P7", "os RAIOS e a GRADE: o raio mais claro que a 4 px de lado, e cada anel (25/50/75%) que esta fora do valor mais claro que a 3 px"),
		("P8", "a PLAQUETA na foto: fundo OPACO 0a1634 (+-0,03), nome amarelo, valor na cor da qualidade e os cantos redondos"),
		("C1", "a RODA DO MOUSE em cima do diagrama ROLA a pagina (regressao: nenhuma linha de hoje a decide)"),
		("C2", "PARADO, o diagrama nao se redesenha em 1 s"),
		("C3", "a roda do mouse em cima de uma PLAQUETA tambem rola a pagina"),
		("S1", "SOLTO, o perfil conhecido: as fracoes pela porta, as pontas laranja na foto e o gomo sem area sem laranja"),
		("S2", "SOLTO, tudo zero: as fracoes sao 0 e nao ha laranja dentro do contorno"),
		("S3", "SOLTO, estreito (o pai pede 240 px): o diagrama fica com 284, raio 60, o aro azul na foto a 72 px, e as plaquetas como na G4 (sem encostar)"),
		("S4", "SOLTO, meio-termo (300 px): raio 68 e o aro na foto; largo (600 px): raio 88 e o centro no meio"),
		("S5", "SOLTO, a letra que cresce: a plaqueta cresce e se rearruma sozinha, e com a letra de volta volta ao tamanho; as dos lados ficam DENTRO"),
		("S6", "SOLTO, um valor NaN: o jogo segue, o diagrama se desenha, as fracoes sao finitas e a do NaN e 0 (a ponta dele no centro)"),
		("S7", "SOLTO, tudo zero: os oito raios e os TRES aneis da grade (25/50/75%) na foto, e nenhum anel entre eles"),
		("S8", "SOLTO, um valor NEGATIVO: a fracao dele e 0 e a ponta laranja dele fica no centro"),
		("S9", "nenhum erro de triangulacao do motor desenhando os soltos, e o ouvido ouve o do controle (um poligono que se cruza)"),
		("S10", "na janela MINIMA do menu (520 x 320), o diagrama da pagina: >= 284 px, o raio da regra e as plaquetas como na G4"),
		("S11", "SOLTO, o tamanho ESCRITO em 200 x 200: o minimo combinado e 284 x 262, o tamanho fica nele e o raio e 60"),
		("S12", "SOLTO, o raio SEM PISO: de 284 a 400 px, em cada largura o raio e a conta (metade - 82, ate 88), 284 dando 60"),
	];

	private int _ok, _falhou;
	private readonly HashSet<string> _medidas = [];
	private OuvidoDoDiagrama? _ouvido;
	private CanvasLayer? _palco;
	private ArranjoDaInterface? _arranjoAntes;
	private bool _naoGravavaAntes;

	private static GameClient? C => GameClient.Instance;
	private static GameServer? S => GameServer.Instance;
	private static MenuJogo? M => MenuJogo.Instancia;
	private static double Agora => Time.GetTicksMsec() / 1000.0;

	private void Afirmar(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ok++; GD.Print($"{P}  OK   {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhou++; GD.Print($"{P}  FALHA   {nome}   [{detalhe}]"); }
	}

	/// <summary>Uma guarda de palco: o que tem de estar de pe pra regua seguinte medir alguma coisa. Reprovada, conta como falha.</summary>
	private bool Montagem(string nome, bool cond, string detalhe = "")
	{
		Afirmar($"(montagem) {nome}", cond, detalhe);
		return cond;
	}

	private void Regua(string id, bool cond, string detalhe)
	{
		_medidas.Add(id);
		Afirmar($"{id}. {Array.Find(Reguas, r => r.Id == id).Nome}", cond, detalhe);
	}

	private static void Nota(string texto) => GD.Print($"{P}  --   {texto}");

	public override void _Ready() => _ = Rodar();

	private async Tarefa Rodar()
	{
		try { await Percurso(); }
		catch (Exception e)
		{
			Montagem("o roteiro correu ate o fim sem excecao", false, $"{e.GetType().Name}: {e.Message}");
			GD.Print(e.ToString());
		}
		finally { Desmontar(); }
		Fechar();
	}

	/// <summary>Devolve o que o palco mexeu: o HUD e o chat, o menu, o palco dos soltos, o ouvido e o arranjo do menu.</summary>
	private void Desmontar()
	{
		Mostrar(true);
		if (_palco != null && IsInstanceValid(_palco)) _palco.QueueFree();
		if (_ouvido != null) OS.RemoveLogger(_ouvido);
		if (M is { } menu && IsInstanceValid(menu) && menu.Visible) menu.Fechar();
		if (_arranjoAntes != null)
		{
			Boot.Config.Arranjo = _arranjoAntes;
			Janelas.Avisar();
			Janelas.NaoGravaDeTeste = _naoGravavaAntes;
		}
	}

	private void Fechar()
	{
		foreach ((string id, string nome) in Reguas)
			if (!_medidas.Contains(id)) Afirmar($"{id}. {nome}", false, "SEM MEDIDA: a fase dela nao rodou");
		if (_ouvido is { Outros: > 0 } o) Nota($"o motor logou {o.Outros} erro(s) de outra natureza; o primeiro: {o.PrimeiroOutro}");
		// O VEREDITO NA ULTIMA LINHA: e com ele que a regex de fim do lancador casa
		GD.Print(_falhou == 0 ? $"{P}===== TUDO OK ({_ok} reguas) =====" : $"{P}===== {_falhou} FALHA(S) =====");
		GetTree().Quit(_falhou == 0 ? 0 : 1);
	}

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	private async Tarefa Percurso()
	{
		bool pronto = await Ate(() => C is { Connected: true, LocalId: > 0 } c && c.Atributos.PhysOff > 0 && World.Instancia?.PosicaoLocal != null
									  && Hud.Instancia != null && M != null, 90);
		if (!Montagem("em 90 s o cliente conectou, o mundo nasceu, o menu existe e a ficha lenta trouxe os atributos", pronto)) return;
		GameClient cli = C!;
		MenuJogo menu = M!;

		// O OUVIDO ENTRA ANTES DE QUALQUER DESENHO: o controle dele (um triangulo torto) roda nos soltos, e e la que ele tem de ficar calado
		_ouvido = new OuvidoDoDiagrama();
		OS.AddLogger(_ouvido);

		// O AQUECIMENTO ANTES DE TUDO: o ensaio dos efeitos caindo no meio de uma foto alonga os quadros (a licao do `RoboDoTempoParado`)
		await Ate(() => Aquecimento.Terminou && Aquecimento.Ensaiou, 45);
		// O MEIO-DIA E O CEU LIMPO (so com o servidor neste processo): a chuva desenha por cima da tela, e a foto mede a tela
		if (S is { Running: true } srv)
		{
			cli.SendVerbo("admin_meio_dia");
			srv.EmbateDeFoto_CeuLimpo(cli.LocalId);
			await EsperarOCeuLimpo();
		}
		ArranjoDeFabrica();
		Nota($"janela {GetViewport().GetVisibleRect().Size}; nome {cli.LocalName}; raca {cli.Atributos.Raca}");

		await APagina(cli, menu);
		if (menu.Visible) menu.Fechar();
		await Desenhados(3);
		await OsSoltos();
	}

	/// <summary>
	/// O MENU NA JANELA DE FABRICA: o `config.json` desta maquina pode ter o menu arrastado, redimensionado ou destacado, e a G2 mede o
	/// diagrama na janela de 760 x 580 (e a S10 poe o menu na janela minima). A troca e SEMPRE por um arranjo NOVO e so na memoria
	/// (`NaoGravaDeTeste`): o objeto da maquina nao e tocado em campo nenhum, e o `Desmontar` o devolve inteiro.
	/// </summary>
	private void ArranjoDeFabrica()
	{
		ArranjoDaInterface a = Janelas.Arranjo;
		_arranjoAntes = a;
		_naoGravavaAntes = Janelas.NaoGravaDeTeste;
		Janelas.NaoGravaDeTeste = true;
		Boot.Config.Arranjo = new ArranjoDaInterface();
		Janelas.Avisar();
		if (a.MenuMexido || a.MenuDestacado) Nota("o menu estava mexido ou destacado no config.json: a bancada usa o arranjo de fabrica (so na memoria)");
	}

	// =====================================================================
	// A PAGINA DE VERDADE -- o menu P aberto na Stats
	// =====================================================================
	private async Tarefa APagina(GameClient cli, MenuJogo menu)
	{
		// O P DO DEDO primeiro (o caminho do `RoboDasAbas`); a janela de bancada pode nao ter o foco, e ai a porta abre
		if (!menu.Visible)
		{
			GetViewport().PushInput(new InputEventKey { Keycode = Key.P, PhysicalKeycode = Key.P, Unicode = 'p', Pressed = true });
			await Quadros(3);
		}
		if (!menu.Visible)
		{
			Nota("a tecla P nao abriu o menu (janela sem foco?): aberto pela porta `Abrir`");
			menu.Abrir();
			await Quadros(3);
		}
		if (!Montagem("o menu P esta aberto, embutido e na tela", NoLugar(menu) && !menu.Destacado,
					  $"aceso {menu.Visible}, deslocado {menu.Offset}, destacado {menu.Destacado}"))
			return;
		if (menu.DestinoDeTeste453("Stats") is { } aba) aba.EmitSignal(BaseButton.SignalName.Pressed);
		bool naStats = await Ate(() => menu.AbaDeTeste == "Stats" && menu.PaginaDeTeste("Stats") is { Visible: true }, 3);
		if (!Montagem("o botao da aba Stats abriu a pagina dela", naStats, menu.AbaDeTeste)) return;

		// O REDESENHO FORCADO poe a pagina e a ficha no MESMO quadro (o `RoboDasAbas.F2_Stats`): a ficha lida logo depois e a da montagem
		menu.ForcarRedesenho();
		await Quadros(2);
		Control pg = menu.PaginaDeTeste("Stats")!;
		Protocol.AtributosState a = cli.Atributos;
		float[] v = DaFicha(a);
		PanelContainer? cartao = CartaoPorTitulo(pg, "Atributos");
		DiagramaDeAtributos? diag = cartao == null ? null : Todos(cartao).OfType<DiagramaDeAtributos>().FirstOrDefault();

		// ---- E1 ----
		List<string> nomes = diag == null ? [] : [.. Enumerable.Range(0, diag.EixosDeTeste).Select(diag.NomeDeTeste)];
		List<string> colunas = diag == null ? [] : [.. Enumerable.Range(0, diag.GetChildCount()).Select(i => ColunaDaPlaqueta(diag, i))
																	   .Select(c => c?.GetMeta("linha").AsString() ?? "(sem coluna)")];
		Regua("E1", diag != null && diag.IsVisibleInTree() && diag.EixosDeTeste == 8 && nomes.SequenceEqual(Nomes) && colunas.SequenceEqual(Nomes),
			  diag == null ? $"nao ha DiagramaDeAtributos no cartao \"Atributos\" (cartao {(cartao == null ? "ausente" : "presente")})"
						   : $"visivel {diag.IsVisibleInTree()}; {diag.EixosDeTeste} eixo(s) [{string.Join(", ", nomes)}]; plaquetas [{string.Join(", ", colunas)}]");
		if (diag == null || cartao == null) return;

		int remontagens = menu.RemontagensDaAbaDeTeste("Stats");
		bool assentou = await Assentar(diag, true);
		if (!Montagem("o diagrama da pagina se desenhou (DesenhosDeTeste > 0) e as plaquetas assentaram", assentou && diag.DesenhosDeTeste > 0,
					  IsInstanceValid(diag) ? $"{diag.DesenhosDeTeste} desenho(s), tamanho {diag.Size}" : "a pagina remontou: o diagrama achado morreu"))
			return;

		MedirAEstrutura(menu, pg, diag, a, v);
		float[] fr = Fracoes(v);
		MedirAGeometria(menu, diag, v, fr);
		await MedirNaFoto(menu, cartao, diag, v, fr, remontagens);
		// POR ULTIMO NA PAGINA: a janela minima mexe no tamanho do menu (e o diagrama pode ser outro, se a pagina remontou na C2)
		if (DiagramaDaPagina(menu) is { } vivo) await NaJanelaMinima(menu, vivo);
	}

	// ---- E2-E5 ----
	private void MedirAEstrutura(MenuJogo menu, Control pg, DiagramaDeAtributos diag, Protocol.AtributosState a, float[] v)
	{
		// E2: as barras que ficaram na aba
		List<string> barras = [.. Todos(pg).OfType<ProgressBar>().Where(b => b.IsVisibleInTree() && b.HasMeta("barra")).Select(b => b.GetMeta("barra").AsString())];
		string[] vitais = ["Vida", "Ki", "Vigor", "Nutrição"];
		Regua("E2", vitais.All(barras.Contains) && !Nomes.Any(barras.Contains), $"barras na aba: {string.Join(", ", barras)}");

		// E3: o corpo do cartao, depois do diagrama -- a linha da Forca de Vontade e a nota
		Node corpo = diag.GetParent();
		int i0 = diag.GetIndex();
		Node? linha = i0 + 1 < corpo.GetChildCount() ? corpo.GetChild(i0 + 1) : null;
		Node? nota = i0 + 2 < corpo.GetChildCount() ? corpo.GetChild(i0 + 2) : null;
		string vontade = $"{a.Willpower:0.##}", escrito = menu.ValorDesenhado("Stats", "Força de Vontade") ?? "(nulo)";
		bool e3 = linha is HBoxContainer h && h.HasMeta("linha") && h.GetMeta("linha").AsString() == "Força de Vontade" && escrito == vontade
				  && nota is Label n && n.Text.Contains("SUA média", StringComparison.Ordinal);
		Regua("E3", e3, $"depois do diagrama: {linha?.GetType().Name} \"{linha?.GetMeta("linha", "").AsString()}\" = \"{escrito}\" "
						+ $"(ficha {vontade}); depois: {nota?.GetType().Name} \"{(nota as Label)?.Text}\"");

		// E4: o texto pela porta do menu e a cor do Label, pela regra do `ui_qual()` refeita aqui (a media na ordem da roda, em float)
		float media = Media(v);
		bool e4 = true;
		var d4 = new List<string>();
		for (int i = 0; i < Nomes.Length; i++)
		{
			(string qual, Color cor) = Qualidade(v[i], media);
			string esperado = $"{v[i] * 10:0}   ({qual})", lido = menu.ValorDesenhado("Stats", Nomes[i]) ?? "(nulo)";
			Color? naLetra = LetrasDaPlaqueta(diag, i).Valor?.GetThemeColor("font_color");
			bool certo = lido == esperado && naLetra is { } c && Distancia(c, cor) <= 0.002f;
			e4 &= certo;
			d4.Add($"{Nomes[i]} \"{lido}\"{(certo ? "" : $" (esperado \"{esperado}\" na cor {Rgb(cor)}, letra {(naLetra is { } l ? Rgb(l) : "-")})")}");
		}
		Regua("E4", e4, $"media {media * 10:0.0}: " + string.Join("; ", d4));

		// E5: a plaqueta de cada eixo, pela arvore
		bool e5 = true;
		var d5 = new List<string>();
		for (int i = 0; i < diag.GetChildCount(); i++)
		{
			Node chapa = diag.GetChild(i);
			VBoxContainer? col = ColunaDaPlaqueta(diag, i);
			(Label? nome, Label? valor) = LetrasDaPlaqueta(diag, i);
			bool certo = chapa is PanelContainer pc && pc.GetChildCount() == 1 && col != null && col.GetChildCount() == 2 && nome != null && valor != null
						 && nome.Text == Nomes[i] && Letra(nome, LetraDoNome) && Letra(valor, LetraDoValor)
						 && Distancia(nome.GetThemeColor("font_color"), CorDoNome) <= 0.002f && Perto(NaTela(pc).Position, diag.PlaquetaNaTelaDeTeste(i).Position);
			e5 &= certo;
			if (!certo)
				d5.Add($"{i}: {chapa.GetType().Name} com {chapa.GetChildCount()} filho(s), coluna {col?.GetChildCount()}; nome \"{nome?.Text}\" "
					   + $"{(nome == null ? "" : DaLetra(nome))}; valor {(valor == null ? "-" : DaLetra(valor))}");
		}
		Regua("E5", e5 && diag.GetChildCount() == Nomes.Length,
			  d5.Count == 0 ? $"{diag.GetChildCount()} plaquetas, cada uma uma coluna de dois Label centrados (o nome de 11 px, o valor de 10), "
							  + $"o nome em {Rgb(CorDoNome)}"
							: string.Join("; ", d5));
	}

	// ---- G1-G5 ----
	private void MedirAGeometria(MenuJogo menu, DiagramaDeAtributos diag, float[] v, float[] fr)
	{
		int n = diag.EixosDeTeste;
		int maior = Array.IndexOf(v, v.Max());
		bool g1 = Enumerable.Range(0, n).All(i => Math.Abs(diag.FracaoDeTeste(i) - fr[i]) <= 0.001f) && Math.Abs(diag.FracaoDeTeste(maior) - 1f) <= 0.001f;
		Regua("G1", g1, "porta / ficha: " + string.Join("; ", Enumerable.Range(0, n).Select(i => $"{diag.FracaoDeTeste(i):0.000}/{fr[i]:0.000}")));

		Rect2 rd = NaTela(diag);
		bool centro = Enumerable.Range(0, n).All(i => diag.PontoNaTelaDeTeste(i, 0).DistanceTo(rd.GetCenter()) <= 0.5f);
		Vector2 janela = menu.RetanguloDeTeste.Size;
		// (a janela de fabrica do menu e 760 x 580: `Janelas.MenuDeFabrica`, e e nela que o cartao tem o miolo das contas acima)
		Regua("G2", Math.Abs(diag.RaioDeTeste - RaioDaPagina) <= 0.01f && Math.Abs(rd.Size.Y - Altura) <= 0.5f && rd.Size.X >= LarguraDaPagina - 0.5f && centro
					&& Perto(janela, new Vector2(760, 580)),
			  $"raio {diag.RaioDeTeste:0.00}; controle {rd}; centro {diag.PontoNaTelaDeTeste(0, 0)} (meio {rd.GetCenter()}); janela do menu {janela}");

		Regua("G3", Horario(diag, RaioDaPagina, out string d3), d3);

		Regua("G4", PlaquetasNoLugar(diag, true, out string d4), d4);

		bool g5 = true;
		var d5 = new List<string>();
		for (int i = 0; i < n; i++)
		{
			Vector2 tem = diag.PlaquetaNaTelaDeTeste(i).Size, quer = TamanhoDaLetra(diag, i);
			g5 &= Perto(tem, quer);
			d5.Add($"{i}: {tem.X:0.#}x{tem.Y:0.#}" + (Perto(tem, quer) ? "" : $" (a letra pede {quer.X:0.#}x{quer.Y:0.#})"));
		}
		Regua("G5", g5, string.Join("; ", d5));
	}

	/// <summary>G3: o angulo de cada ponta, medido a partir do topo em sentido horario, e o comprimento dela.</summary>
	private static bool Horario(DiagramaDeAtributos d, float raio, out string detalhe)
	{
		bool ok = d.EixosDeTeste == 8;
		var det = new List<string>();
		for (int i = 0; i < d.EixosDeTeste; i++)
		{
			Vector2 ponta = d.PontoNaTelaDeTeste(i, 1) - d.PontoNaTelaDeTeste(i, 0);
			// (y da tela cresce pra baixo: o topo e -y, e a direita e +x -- entao atan2(x, -y) da 0 em cima e 90 a direita)
			float angulo = (Mathf.RadToDeg(Mathf.Atan2(ponta.X, -ponta.Y)) + 360f) % 360f, quer = 45f * i;
			float erro = Math.Abs((angulo - quer + 540f) % 360f - 180f);
			bool certo = erro <= 0.5f && Math.Abs(ponta.Length() - raio) <= 0.5f;
			ok &= certo;
			det.Add($"{i}: {angulo:0.0} graus, {ponta.Length():0.0} px" + (certo ? "" : " X"));
		}
		detalhe = $"raio {raio}: " + string.Join("; ", det);
		return ok;
	}

	/// <summary>
	/// G4: cada plaqueta dentro do controle e (com `foraDoRaio`) do lado de fora do raio, nenhuma encostando em outra, o centro dela a 30
	/// graus da direcao do eixo, e encostada na ponta + 10 pelo lado de DENTRO dela: a de cima pela base, a da direita pela esquerda, as
	/// diagonais pela quina -- salvo o aperto nos LADOS do controle (so em X: a producao nao aperta em Y), que a empurra pra dentro.
	/// (Sem a folga em Y, a plaqueta que o `Arrumar` esquecesse no canto (0,0) nao passa mais pela do eixo 7: achado do cetico da matriz.)
	/// </summary>
	private static bool PlaquetasNoLugar(DiagramaDeAtributos d, bool foraDoRaio, out string detalhe)
	{
		Rect2 rd = NaTela(d);
		Vector2 c = d.PontoNaTelaDeTeste(0, 0);
		float raio = d.RaioDeTeste;
		bool ok = true;
		var det = new List<string>();
		for (int i = 0; i < d.EixosDeTeste; i++)
		{
			Rect2 q = d.PlaquetaNaTelaDeTeste(i);
			Vector2 dir = (d.PontoNaTelaDeTeste(i, 1) - c).Normalized(), alvo = d.PontoNaTelaDeTeste(i, (raio + FolgaDaPlaqueta) / raio);
			bool dentro = rd.Grow(0.5f).Encloses(q);
			float longe = DistanciaAoRetangulo(c, q);
			bool fora = !foraDoRaio || longe >= raio - 0.5f;
			float desvio = Mathf.RadToDeg(dir.AngleTo(q.GetCenter() - c));
			bool doLado = Math.Abs(desvio) <= 30f;
			// O PONTO DA PLAQUETA QUE ENCOSTA: em cada sentido, o lado de dentro (a direcao arredondada diz qual: +1 o comeco, -1 o fim, 0 o meio)
			float ax = Math.Round(dir.X) > 0 ? q.Position.X : Math.Round(dir.X) < 0 ? q.End.X : q.GetCenter().X;
			float ay = Math.Round(dir.Y) > 0 ? q.Position.Y : Math.Round(dir.Y) < 0 ? q.End.Y : q.GetCenter().Y;
			bool apertoX = q.Position.X <= rd.Position.X + 0.5f || q.End.X >= rd.End.X - 0.5f;
			bool encosta = (Math.Abs(ax - alvo.X) <= 0.5f || apertoX) && Math.Abs(ay - alvo.Y) <= 0.5f;
			bool sozinha = true;
			for (int j = 0; j < d.EixosDeTeste; j++)
				if (j != i && q.Intersects(d.PlaquetaNaTelaDeTeste(j))) { sozinha = false; det.Add($"{i} encosta na {j}"); }
			bool certo = dentro && fora && doLado && encosta && sozinha;
			ok &= certo;
			if (!certo)
				det.Add($"{i}: {q} dentro {dentro}, a {longe:0.0} do centro (raio {raio:0.0}), {desvio:0} graus do eixo, encosta em ({ax:0.0},{ay:0.0}) "
						+ $"pedido {alvo} (aperto em X {apertoX})");
		}
		detalhe = det.Count == 0 ? $"as {d.EixosDeTeste} plaquetas no lugar, controle {rd}" : string.Join("; ", det);
		return ok;
	}

	/// <summary>O tamanho que a letra pede pra plaqueta `i`: a maior das duas + 14, e as duas - 2 + 3.</summary>
	private static Vector2 TamanhoDaLetra(DiagramaDeAtributos d, int i)
	{
		(Label? nome, Label? valor) = LetrasDaPlaqueta(d, i);
		if (nome == null || valor == null) return new Vector2(-1, -1);
		Vector2 a = nome.GetCombinedMinimumSize(), b = valor.GetCombinedMinimumSize();
		return new Vector2(Math.Max(a.X, b.X) + LadosDaPlaqueta, a.Y + b.Y + VaoDasLetras + CimaEBaixo);
	}

	// ---- P1-P8, C1-C3 ----
	private async Tarefa MedirNaFoto(MenuJogo menu, PanelContainer cartao, DiagramaDeAtributos diag, float[] v, float[] fr, int remontagens)
	{
		// A PAGINA ROLA ATE O DIAGRAMA: na janela de fabrica o cartao "Atributos" comeca na metade de baixo (a foto `stats_topo` de hoje)
		ScrollContainer rol = menu.RolagemDeTeste;
		rol.ScrollVertical += (int)Math.Floor(NaTela(diag).Position.Y - (NaTela(rol).Position.Y + 6));
		await Desenhados(2);
		if (!Montagem("a pagina nao remontou desde que o diagrama foi achado (um numero da ficha lenta mudou)", Vivo(diag, menu, remontagens),
					  $"remontagens da Stats {remontagens} -> {menu.RemontagensDaAbaDeTeste("Stats")}"))
			return;
		Rect2 visivel = NaTela(rol).Intersection(NaTela(diag));
		if (!Montagem("o diagrama inteiro esta na area visivel da pagina", NaTela(rol).Grow(-1).Encloses(NaTela(diag)),
					  $"pagina {NaTela(rol)}, diagrama {NaTela(diag)}, rolagem {rol.ScrollVertical}"))
			return;
		if (!Montagem("o menu continua aberto e no lugar (nenhuma cutscene o tirou da tela)", NoLugar(menu), $"deslocado {menu.Offset}")) return;

		// (a assinatura leva as remontagens da aba: o node morto nao e lido, e a foto de um quadro de outra pagina nao vale)
		string Assinatura() => Vivo(diag, menu, remontagens) ? $"{diag.DesenhosDeTeste}|{rol.ScrollVertical}|{NaTela(diag)}" : "remontou";
		// A FOTO DO DONO PRIMEIRO, como a tela e (HUD e chat incluidos); a que se mede sai sem eles
		if (await Foto(Assinatura) is { } doDono) Salvar(doDono, "1-stats", IsInstanceValid(cartao) ? NaTela(cartao) : new Rect2());
		Image? foto = await FotoLimpa(Assinatura);
		if (!Montagem("a foto de medir saiu", foto != null, "headless nao renderiza: suba com janela")) return;
		if (!Montagem("a pagina nao remontou durante as fotos (o diagrama das portas e o da foto)", Vivo(diag, menu, remontagens),
					  $"remontagens da Stats {remontagens} -> {menu.RemontagensDaAbaDeTeste("Stats")}"))
			return;

		var r = new Roda(diag, visivel.Grow(-1));
		Vector2[] valor = r.Valor(fr);
		MedirAsPontas(foto!, r, fr);
		MedirODisco(foto!, r);
		MedirOPreto(foto!, r, valor);
		MedirOLeque(foto!, r, fr, valor);
		MedirABorda(foto!, r, valor);
		MedirRaiosEGrade(foto!, r, fr, valor);
		MedirAsPlaquetas(foto!, r, diag, v);

		// C2: PARADO. Um segundo em que a PAGINA remontou (um numero da ficha lenta mudou: o node e outro) nao diz nada do diagrama --
		// mede de novo, no diagrama novo, ate tres vezes. (Regressao: o diagrama de hoje so se redesenha quando o motor pede (o tamanho
		// mudou, ou ele entrou na tela); a regua pega quem o ponha a redesenhar por quadro. A linha que ela le e o contador da DA:124.)
		bool c2 = false, medido = false;
		string d2 = "SEM MEDIDA: a pagina remontou em cada segundo medido (ou o diagrama sumiu dela)";
		for (int vez = 0; vez < 3 && !medido; vez++)
		{
			if (vez > 0)
			{
				if (DiagramaDaPagina(menu) is not { } novo || !await Assentar(novo, false)) break;
				diag = novo;
			}
			int r0 = menu.RemontagensDaAbaDeTeste("Stats"), d0 = diag.DesenhosDeTeste;
			await Segundos(1.0);
			if (!Vivo(diag, menu, r0))
			{
				Nota($"C2: a pagina remontou no segundo medido ({vez + 1}a vez): de novo, no diagrama novo");
				continue;
			}
			medido = true;
			c2 = diag.DesenhosDeTeste == d0;
			d2 = $"desenhos {d0} -> {diag.DesenhosDeTeste} em 1 s";
		}
		Regua("C2", medido && c2, d2);
		if (!medido) return;

		// C1 e C3: a roda do mouse, por ULTIMO na pagina -- o evento mexe a rolagem e o lugar do mouse. O ponto tem de cair DENTRO da
		// pagina visivel (a remontagem da C2 pode ter mexido a rolagem): fora dela a roda iria pro mundo, e o zoom do mundo grava o
		// `config.json` -- com o arranjo da bancada dentro. As duas sao REGRESSAO: nenhuma linha de hoje do diagrama decide a roda (o
		// filtro do mouse saiu da producao: no Godot 4 a roda atravessa ate um controle que para o mouse), e a regua cobra so o que o
		// jogador ve -- a pagina rola. O filtro do mouse do diagrama sai no detalhe, sem ser cobrado.
		Vector2 centro = diag.PontoNaTelaDeTeste(0, 0);
		if (NaTela(rol).Grow(-1).HasPoint(centro))
		{
			(bool rolou, string d1) = await Rolar(rol, centro);
			Regua("C1", rolou, $"{d1}; o filtro do mouse do diagrama {diag.MouseFilter} (nao cobrado)");
		}
		else Regua("C1", false, $"SEM MEDIDA: o centro do diagrama {centro} nao esta na pagina visivel {NaTela(rol)}");
		Rect2 plaqueta = diag.PlaquetaNaTelaDeTeste(0);
		if (NaTela(rol).Grow(-1).Encloses(plaqueta))
		{
			(bool rolouNela, string d3) = await Rolar(rol, plaqueta.GetCenter());
			Regua("C3", rolouNela, $"em cima da plaqueta 0 {plaqueta}: {d3}");
		}
		else Regua("C3", false, $"SEM MEDIDA: a plaqueta 0 {plaqueta} nao esta inteira na pagina visivel {NaTela(rol)}");
	}

	/// <summary>
	/// S10: O MENU NA JANELA MINIMA (`Janelas.MenuMinimo`, 520 x 320, no arranjo da bancada, so na memoria). E nela que o cartao
	/// "Atributos" fica no mais estreito que o jogador consegue -- a coluna da grade nao desce abaixo da linha mais comprida dos cartoes
	/// dela, e a pagina ganha rolagem do lado --, e e la que as plaquetas tem menos lugar. A largura e a que o jogo der (sai no detalhe):
	/// a regua pede o raio pela regra escrita aqui e as plaquetas no lugar, como na G4. No fim o menu volta pra janela de fabrica.
	/// </summary>
	private async Tarefa NaJanelaMinima(MenuJogo menu, DiagramaDeAtributos diag)
	{
		ArranjoDaInterface a = Janelas.Arranjo;
		float antes = NaTela(diag).Size.X;
		int remontagens = menu.RemontagensDaAbaDeTeste("Stats");
		Janelas.GuardarMenu(a, new Rect2(new Vector2(40, 40), Janelas.MenuMinimo), GetViewport().GetVisibleRect().Size);
		Janelas.Avisar();
		try
		{
			bool encolheu = await Ate(() => menu.RetanguloDeTeste.Size.X < Janelas.MenuDeFabrica.X - 1, 3) && await Assentar(diag, false)
							&& Vivo(diag, menu, remontagens);
			if (!Montagem("o menu foi pra janela minima e o diagrama da pagina assentou nela", encolheu,
						  $"menu {menu.RetanguloDeTeste}; remontagens da Stats {remontagens} -> {menu.RemontagensDaAbaDeTeste("Stats")}"))
				return;
			// (a regra sem piso: o diagrama nunca fica mais estreito que a largura minima, e a S10 cobra isso tambem; a largura na unidade
			// do controle, a mesma da porta do raio)
			float largura = diag.Size.X, quer = Math.Min(largura / 2 - FolgaDosLados, RaioDaPagina);
			bool lugar = PlaquetasNoLugar(diag, true, out string d);
			Regua("S10", largura >= LarguraMinima - 0.5f && Math.Abs(diag.RaioDeTeste - quer) <= 0.01f && lugar,
				  $"menu {menu.RetanguloDeTeste.Size}; diagrama {largura:0} px (na de fabrica {antes:0}), raio {diag.RaioDeTeste:0.00} (a regra da "
				  + $"{quer:0.00}); {d}");
		}
		finally
		{
			a.MenuMexido = false;
			Janelas.Avisar();
		}
	}

	/// <summary>O diagrama da pagina Stats de AGORA: uma remontagem da pagina mata o node de antes e poe outro no lugar.</summary>
	private static DiagramaDeAtributos? DiagramaDaPagina(MenuJogo menu) =>
		menu.PaginaDeTeste("Stats") is { } pg && CartaoPorTitulo(pg, "Atributos") is { } c ? Todos(c).OfType<DiagramaDeAtributos>().FirstOrDefault() : null;

	/// <summary>O diagrama ainda e o da pagina: o node vive e a aba nao remontou desde a contagem dada.</summary>
	private static bool Vivo(DiagramaDeAtributos d, MenuJogo menu, int remontagens) =>
		IsInstanceValid(d) && d.IsInsideTree() && menu.RemontagensDaAbaDeTeste("Stats") == remontagens;

	/// <summary>
	/// A RODA DO MOUSE COMO O JOGADOR A MANDA: o mouse vai ao ponto e da um clique de roda (aperta e solta), pela porta de entrada do
	/// viewport (`PushInput` em pixels dele, o jeito do `RoboDaV021`): quem responde e o controle debaixo do mouse, e nada passa pelo
	/// `Input` (as acoes e o lugar do mouse do jogo ficam quietos). Desce se ha QUALQUER coisa a descer, senao sobe -- a roda que a
	/// pagina nao usa passa adiante, e a do mundo mexe no zoom (que grava o `config.json`). A rolagem volta pro lugar no fim. Sem o que
	/// rolar, nao finge: SEM MEDIDA.
	/// </summary>
	private async System.Threading.Tasks.Task<(bool, string)> Rolar(ScrollContainer rol, Vector2 ponto)
	{
		VScrollBar barra = rol.GetVScrollBar();
		int max = (int)(barra.MaxValue - barra.Page), antes = rol.ScrollVertical;
		if (max <= 0) return (false, $"SEM MEDIDA: a pagina nao tem o que rolar (maximo {barra.MaxValue}, pagina {barra.Page})");
		bool desce = antes < max;
		MouseButton botao = desce ? MouseButton.WheelDown : MouseButton.WheelUp;
		Viewport tela = GetViewport();
		tela.PushInput(new InputEventMouseMotion { Position = ponto, GlobalPosition = ponto }, true);
		foreach (bool aperta in (bool[])[true, false])
			tela.PushInput(new InputEventMouseButton { ButtonIndex = botao, Pressed = aperta, Factor = 1f, Position = ponto, GlobalPosition = ponto }, true);
		bool mudou = await Ate(() => desce ? rol.ScrollVertical > antes : rol.ScrollVertical < antes, 1.5);
		int depois = rol.ScrollVertical;
		rol.ScrollVertical = antes;
		await Desenhados(2);
		return (mudou, $"roda {(desce ? "pra baixo" : "pra cima")} em {ponto}: rolagem {antes} -> {depois} (maximo {max})");
	}

	// ---- P1, P2 ----
	private void MedirAsPontas(Image foto, Roda r, float[] fr)
	{
		(bool p1, string d1) = Pontas(foto, r, fr, Enumerable.Range(0, r.N));
		Regua("P1", p1, d1);

		int maior = Array.IndexOf(fr, fr.Max()), menor = Array.IndexOf(fr, fr.Min());
		Vector2 pMaior = r.Em(maior, 1), pMenor = r.Em(menor, 1);
		List<Color> naMaior = Quadrado(foto, pMaior, 1.5f), naMenor = Quadrado(foto, pMenor, 1.5f);
		float laranjaNoMaior = naMaior.Count == 0 ? -1 : naMaior.Max(RmB), laranjaNoMenor = naMenor.Count == 0 ? 1 : naMenor.Max(RmB);
		Color claro = naMenor.Count == 0 ? Colors.Black : naMenor.MaxBy(c => Lum(c));
		// (o contorno e a cor do texto, e6e9f2: R, G e B altos e parecidos; a 70% sobre o disco ainda da >= 0,6 e 0,1 de espalhamento)
		bool contorno = claro.R > 0.6f && claro.G > 0.6f && claro.B > 0.6f && Espalhamento(claro) < 0.15f;
		Regua("P2", r.Livre(pMaior) && r.Livre(pMenor) && fr[menor] < 0.85f && laranjaNoMaior > LaranjaForte && laranjaNoMenor < 0.2f && contorno,
			  $"maior (eixo {maior}) R-B {laranjaNoMaior:0.00} na ponta {pMaior}; menor (eixo {menor}, fracao {fr[menor]:0.00}) R-B {laranjaNoMenor:0.00}, "
			  + $"o mais claro {Rgb(claro)}");
	}

	/// <summary>
	/// P1 (e S1, S6, S8): andando em cada eixo do centro pra fora, ate o raio + 6 (ou ate a primeira plaqueta), o ultimo pixel de laranja
	/// forte (centro a 0,75 px da linha do eixo) cai em fracao x raio, com a folga da `FolgaDaPonta`: a borda do valor tem 2 px e o brilho
	/// por fora nao e laranja forte. A leitura tem de passar da ponta por 2 px, ou a ponta que fosse alem dela nao se veria.
	/// </summary>
	private (bool, string) Pontas(Image foto, Roda r, float[] fr, IEnumerable<int> eixos)
	{
		bool ok = true;
		var det = new List<string>();
		Vector2[] valor = r.Valor(fr);
		foreach (int i in eixos)
		{
			Vector2 dir = r.Dir[i];
			float quer = fr[i] * r.R, folga = FolgaDaPonta(valor, dir, i), ate = r.R + 6;
			for (float s = 0; s <= ate; s += 1f)
				if (!r.Livre(r.C + dir * s)) { ate = s - 2; break; }
			float ultimo = -1;
			foreach ((float t, _, Color c) in Faixa(foto, r.C, dir, Normal(dir), 0, ate, -0.75f, 0.75f))
				if (RmB(c) > LaranjaForte) ultimo = Math.Max(ultimo, t);
			bool certo = ate >= quer + 2 && (ultimo < 0 ? quer <= folga : Math.Abs(ultimo - quer) <= folga);
			ok &= certo;
			det.Add($"{i}: {(ultimo < 0 ? "nenhum" : $"{ultimo:0.0}")} / {quer:0.0}" + (folga > 3 ? $" (+-{folga:0.0})" : "")
					+ (certo ? "" : $" X (lido ate {ate:0})"));
		}
		return (ok, string.Join("; ", det));
	}

	/// <summary>
	/// A FOLGA DA PONTA `i` (pelo poligono que a FICHA pede): 3 px na ponta que sai pra fora -- a borda de 2 px e o esfumado. Num VALE (a
	/// ponta mais curta que as vizinhas, ou no centro) as bordas do valor saem dela perto do eixo, e o laranja forte delas (a borda com o
	/// brilho por baixo passa de 0,35 ate ~1,65 px da linha) ainda cai a 0,75 px do eixo DEPOIS da ponta: (1,65 + 0,75 cos a) / sen a,
	/// com `a` o angulo entre o eixo e a borda -- 2,8 px a 49 graus (o 0,1 entre dois 1 da S1), 3,1 a 45 (o eixo em zero). A folga e
	/// 0,6 + 2,4 / sen a (um pixel acima da conta), entre 3 e 6; a 90 graus ou mais, 3.
	/// </summary>
	private static float FolgaDaPonta(Vector2[] valor, Vector2 dir, int i)
	{
		int n = valor.Length;
		float menor = 180f;
		foreach (int lado in (int[])[-1, 1])
		{
			// a borda que sai da ponta vai ao primeiro vizinho que nao esta no mesmo lugar (dois eixos em zero sao o mesmo ponto)
			int j = i;
			for (int k = 1; k < n && valor[j].DistanceTo(valor[i]) < 0.5f; k++) j = ((i + lado * k) % n + n) % n;
			Vector2 borda = valor[j] - valor[i];
			if (borda.Length() >= 0.5f) menor = Math.Min(menor, Mathf.RadToDeg(Math.Abs(dir.AngleTo(borda))));
		}
		return menor >= 90f ? 3f : Math.Clamp(0.6f + 2.4f / MathF.Sin(Mathf.DegToRad(menor)), 3f, 6f);
	}

	// ---- P3 ----
	private void MedirODisco(Image foto, Roda r)
	{
		int k = Entre(r, r.R + 5, r.R + Aro, r.R + AroClaro - 0.5f, r.R + AroClaro + 0.5f, r.R + AlemDosAros);
		if (k < 0) { Regua("P3", false, "nenhuma direcao entre dois eixos livre de plaqueta ate o raio + 19"); return; }
		Vector2 m = r.Meio(k);
		Color disco = Pixel(foto, r.C + m * (r.R + 5)), azul = Pixel(foto, r.C + m * (r.R + Aro)), cartao = Pixel(foto, r.C + m * (r.R + AlemDosAros));
		// o aro claro tem 1,5 px (de raio + 14,75 a + 16,25): o mais claro dos dois pixels de FORA do aro azul (raio + 15,75 e + 16,25).
		// O de raio + 15 ficava na beira esfumada do aro azul (que vai ate raio + 15) e passava sem o aro claro: achado do cetico da matriz.
		Color claro = new[] { 0.25f, 0.75f }.Select(o => Pixel(foto, r.C + m * (r.R + AroClaro + o))).MaxBy(c => Lum(c));
		bool p3 = disco.B > disco.R + 0.12f && Lum(disco) < 0.3 && azul.B > 0.6f && azul.B > azul.R + 0.4f
				  && Lum(claro) > Lum(cartao) + 0.1 && claro.B > cartao.B + 0.15f && Distancia(cartao, Tema.PainelClaro) <= FolgaDeCorChapada;
		Regua("P3", p3, $"entre os eixos {k} e {(k + 1) % r.N}: raio+5 {Rgb(disco)}, raio+12 {Rgb(azul)}, raio+15,5 {Rgb(claro)}, raio+19 {Rgb(cartao)} "
						+ $"(o cartao e {Rgb(Tema.PainelClaro)})");
	}

	// ---- P4 ----
	private void MedirOPreto(Image foto, Roda r, Vector2[] valor)
	{
		// o ponto: entre dois eixos (a 22,5 graus dos raios), dentro do contorno por 4 px, fora do valor por 6 (a borda e o brilho), e a
		// 4 px de todo anel da grade; o primeiro que achar, de fora pra dentro
		for (int k = 0; k < r.N; k++)
		{
			Vector2 m = r.Meio(k);
			float contorno = AteOSegmento(r.C, m, r.Em(k, 1), r.Em((k + 1) % r.N, 1));
			float[] aneis = [.. Grade.Select(g => AteOSegmento(r.C, m, r.Em(k, g), r.Em((k + 1) % r.N, g)))];
			for (float s = contorno - 4; s >= 11; s -= 0.5f)
			{
				Vector2 p = r.C + m * s;
				if (!r.Livre(p) || !ForaDoValor(p, valor, 6) || aneis.Any(a => Math.Abs(a - s) < 4)) continue;
				Color mais = Quadrado(foto, p, 1f).MaxBy(c => Lum(c));
				Regua("P4", Lum(mais) < 0.08, $"entre os eixos {k} e {(k + 1) % r.N}, a {s:0.0} px: o mais claro do 3x3 {Rgb(mais)} luz {Lum(mais):0.000}");
				return;
			}
		}
		Regua("P4", false, "nenhum ponto dentro do contorno, fora do valor e longe da grade");
	}

	// ---- P5 ----
	private void MedirOLeque(Image foto, Roda r, float[] fr, Vector2[] valor)
	{
		// o gomo de mais espaco (os dois eixos com valor); no meio dele, a 1/3 e a 4/5 do caminho ate a borda, longe dos aneis
		int k = -1;
		float ate = 0;
		for (int i = 0; i < r.N; i++)
		{
			float d = AteOSegmento(r.C, r.Meio(i), valor[i], valor[(i + 1) % r.N]);
			if (fr[i] > 0 && fr[(i + 1) % r.N] > 0 && d > ate) { ate = d; k = i; }
		}
		if (k < 0 || ate < 30) { Regua("P5", false, $"nenhum gomo com espaco (o maior chega a {ate:0.0} px)"); return; }
		Vector2 m = r.Meio(k);
		float[] aneis = [.. Grade.Select(g => AteOSegmento(r.C, m, r.Em(k, g), r.Em((k + 1) % r.N, g)))];
		float? Achar(float de, float a)
		{
			for (float s = de; s <= a; s += 0.5f)
				if (aneis.All(g => Math.Abs(g - s) >= 3) && r.Livre(r.C + m * s)) return s;
			return null;
		}
		float? meio = Achar(Math.Max(8, 0.25f * ate), 0.4f * ate), beira = Achar(0.7f * ate, ate - 5);
		if (meio == null || beira == null) { Regua("P5", false, $"sem ponto longe dos aneis no gomo {k} (borda a {ate:0.0})"); return; }
		Color cm = Media(Quadrado(foto, r.C + m * meio.Value, 1f)), cb = Media(Quadrado(foto, r.C + m * beira.Value, 1f));
		// (a cor do leque e linear do centro a borda: o R - B sobe 0,71 x 0,42 = 0,30 do centro a borda, e entre os dois pontos >= 0,09)
		Regua("P5", RmB(cb) > RmB(cm) + 0.06f,
			  $"gomo {k} (borda a {ate:0.0} px): a {meio:0.0} {Rgb(cm)} R-B {RmB(cm):0.00}; a {beira:0.0} {Rgb(cb)} R-B {RmB(cb):0.00}");
	}

	// ---- P6 ----
	private void MedirABorda(Image foto, Roda r, Vector2[] valor) => Regua("P6", BordaAcesa(foto, r, valor, out string d), d);

	/// <summary>
	/// A BORDA ACESA no meio de um lado do valor: em cima dela (pixel a 0,5 px) o laranja cheio; a 2,4-3,0 px pra fora (a linha laranja tem
	/// 1 px de cada lado + 1 de esfumado: acabou) ainda ha o brilho (5 px de largura, 2,5 de cada lado); e a 7,5-9 px ja nao ha nada.
	/// </summary>
	private bool BordaAcesa(Image foto, Roda r, Vector2[] valor, out string detalhe)
	{
		for (int k = 0; k < valor.Length; k++)
		{
			Vector2 a = valor[k], b = valor[(k + 1) % valor.Length];
			if (a.DistanceTo(b) < 12) continue;
			Vector2 e = (b - a).Normalized(), meio = (a + b) / 2, n = Normal(e);
			if (n.Dot(meio - r.C) < 0) n = -n;
			Vector2[] pontos = [meio, meio + n * 3, meio + n * 9];
			bool livre = pontos.All(r.Livre) && !Geometry2D.IsPointInPolygon(meio + n * 9, valor)
						 && OutrasBordas(valor, k).All(s => pontos[1..].All(p => DistanciaAoSegmento(p, s.A, s.B) >= 5));
			if (!livre) continue;
			var naBorda = Faixa(foto, meio, e, n, -2, 2, -0.5f, 0.5f);
			var brilho = Faixa(foto, meio, e, n, -2, 2, 2.4f, 3.0f);
			var longe = Faixa(foto, meio, e, n, -2, 2, 7.5f, 9f);
			if (naBorda.Count == 0 || brilho.Count == 0 || longe.Count == 0) continue;
			float cheio = naBorda.Min(x => Distancia(x.Cor, LaranjaCheio)), resto = brilho.Max(x => RmB(x.Cor)), nada = longe.Max(x => RmB(x.Cor));
			detalhe = $"lado {k}-{(k + 1) % valor.Length} (meio {meio}): na borda a {cheio:0.000} do laranja cheio; a 2,4-3 px R-B {resto:0.00}; "
					  + $"a 7,5-9 px R-B {nada:0.00}";
			return cheio <= 0.12f && resto > 0.05f && nada < 0.03f;
		}
		detalhe = "nenhum lado do valor com espaco livre por fora";
		return false;
	}

	// ---- P7 ----
	private void MedirRaiosEGrade(Image foto, Roda r, float[] fr, Vector2[] valor)
	{
		// O RAIO do eixo de menor valor (o que tem mais raio a mostra), entre a ponta do valor e o contorno, a 6 px dos aneis
		int menor = Array.IndexOf(fr, fr.Min());
		string dr = "sem ponto livre no raio do eixo de menor valor";
		bool raio = false;
		for (float s = fr[menor] * r.R + 6; s <= r.R - 4; s += 0.5f)
		{
			if (Grade.Any(g => Math.Abs(g * r.R - s) < 6)) continue;
			// (o detalhe so e trocado pelo ponto que foi MEDIDO: a tentativa tapada devolve vazio)
			if (RaioNaFoto(foto, r, menor, s, valor, out bool claro, out string d)) { raio = claro; dr = d; break; }
		}
		var aneis = new List<string>();
		int medidos = 0;
		bool todos = true;
		foreach (float g in Grade)
		{
			if (!AnelNaFoto(foto, r, g, valor, out bool claro, out string da)) { aneis.Add($"{g:P0}: dentro do valor ou tapado"); continue; }
			medidos++;
			todos &= claro;
			aneis.Add(da);
		}
		Regua("P7", raio && medidos >= 1 && todos, $"{dr}; aneis medidos {medidos}: {string.Join("; ", aneis)}");
	}

	/// <summary>O raio do eixo `i` a `s` px do centro: a linha (pixel a 0,75 px dela) mais clara que a 4 px de cada lado, por 0,05 de luz.</summary>
	private bool RaioNaFoto(Image foto, Roda r, int i, float s, Vector2[] valor, out bool claro, out string detalhe)
	{
		Vector2 dir = r.Dir[i], n = Normal(dir), p = r.C + dir * s;
		claro = false;
		detalhe = "";
		Vector2[] pontos = [p, p + n * 4, p - n * 4];
		if (!pontos.All(x => r.Livre(x) && ForaDoValor(x, valor, 4))) return false;
		double linha = Luz(Faixa(foto, p, dir, n, -1.5f, 1.5f, -0.75f, 0.75f));
		double lado = Math.Max(Luz(Faixa(foto, p, dir, n, -1.5f, 1.5f, 3.25f, 4.75f)), Luz(Faixa(foto, p, dir, n, -1.5f, 1.5f, -4.75f, -3.25f)));
		// (o raio e a cor do texto a 0,3 sobre o preto: luz 0,29 cheia, >= 0,15 no pixel mais perto; ao lado, o preto a 0,02)
		claro = linha > lado + 0.05;
		detalhe = $"raio {i} a {s:0.0} px: linha {linha:0.000}, ao lado {lado:0.000}";
		return true;
	}

	/// <summary>
	/// Um anel da grade (fracao `g`) no meio de um lado livre e fora do valor por 8 px: a linha (pixel a 0,75 px dela) mais clara que a
	/// 3 px pra dentro e pra fora, por 0,04 de luz (a grade e a cor do texto a 0,22 sobre o preto: 0,22 cheia, >= 0,08 no pixel mais perto).
	/// </summary>
	private bool AnelNaFoto(Image foto, Roda r, float g, Vector2[] valor, out bool claro, out string detalhe)
	{
		claro = false;
		detalhe = "";
		for (int k = 0; k < r.N; k++)
		{
			Vector2 m = r.Meio(k), a = r.Em(k, g), b = r.Em((k + 1) % r.N, g);
			float d = AteOSegmento(r.C, m, a, b), ateOValor = AteOSegmento(r.C, m, valor[k], valor[(k + 1) % r.N]);
			Vector2 p = r.C + m * d, e = (b - a).Normalized(), n = Normal(e);
			if (n.Dot(m) < 0) n = -n;
			if (d - ateOValor < 8 || !new[] { p, p + n * 3, p - n * 3 }.All(x => r.Livre(x) && ForaDoValor(x, valor, 4))) continue;
			double linha = Luz(Faixa(foto, p, e, n, -1.5f, 1.5f, -0.75f, 0.75f));
			double lados = Math.Max(Luz(Faixa(foto, p, e, n, -1.5f, 1.5f, 2.25f, 3.75f)), Luz(Faixa(foto, p, e, n, -1.5f, 1.5f, -3.75f, -2.25f)));
			claro = linha > lados + 0.04;
			detalhe = $"{g:P0} entre {k} e {(k + 1) % r.N} a {d:0.0} px: linha {linha:0.000}, dentro/fora {lados:0.000}" + (claro ? "" : " X");
			return true;
		}
		return false;
	}

	// ---- P8 ----
	private void MedirAsPlaquetas(Image foto, Roda r, DiagramaDeAtributos d, float[] v)
	{
		float media = Media(v);
		bool ok = true;
		var det = new List<string>();
		for (int i = 0; i < r.N; i++)
		{
			Rect2 q = r.Plaquetas[i];
			(Label? nome, Label? valor) = LetrasDaPlaqueta(d, i);
			// (a area dos pontos e o controle 1 px pra dentro; a plaqueta apertada na borda encosta nele, e continua inteira na foto)
			if (!r.Area.Grow(1.5f).Encloses(q) || nome == null || valor == null) { ok = false; det.Add($"{i}: fora da area lida ou sem as letras"); continue; }
			// (a chapa e OPACA: a moda dela e a cor exata, com a folga do cartao da P3 -- nada do fundo passa por ela)
			(Color fundo, _) = Moda(foto, NaFoto(foto, q));
			bool chapa = Distancia(fundo, CorDaPlaqueta) <= FolgaDeCorChapada;
			int amarelos = Contar(foto, NaFotoDentro(foto, NaTela(nome)), Amarelo);
			(string qual, _) = Qualidade(v[i], media);
			Func<Color, bool> daQualidade = qual == "alto" ? Verde : qual == "baixo" ? Vermelho : Claro;
			// (as duas letras se encavalam 2 px: o valor e lido abaixo disso)
			Rect2 rv = NaTela(valor);
			int naCor = Contar(foto, NaFotoDentro(foto, new Rect2(rv.Position + new Vector2(0, 2), rv.Size - new Vector2(0, 2))), daQualidade);
			bool cantos = Cantos(q).All(p => Distancia(Pixel(foto, p), fundo) > 0.05f);
			Color beira = Pixel(foto, new Vector2(q.GetCenter().X, q.Position.Y + 1.5f));
			bool redondo = cantos && Distancia(beira, fundo) <= 0.03f;
			// (tres pixels ou mais: um nome de 7 a 15 letras de 11 px tem dezenas de pixels de miolo de traco; um so seria ruido)
			bool certo = chapa && amarelos >= 3 && naCor >= 3 && redondo;
			ok &= certo;
			det.Add($"{i}: fundo {Rgb(fundo)}, {amarelos} amarelo(s), {naCor} na cor de \"{qual}\", cantos {cantos}, beira {Rgb(beira)}" + (certo ? "" : " X"));
		}
		Regua("P8", ok, string.Join("; ", det));
	}

	/// <summary>Os pixels dos quatro cantos de um retangulo, a 0,5 e a 1,5 px pra dentro (fora de um canto redondo de raio 8).</summary>
	private static IEnumerable<Vector2> Cantos(Rect2 q)
	{
		foreach (float o in (float[])[0.5f, 1.5f])
		{
			yield return q.Position + new Vector2(o, o);
			yield return new Vector2(q.End.X - o, q.Position.Y + o);
			yield return new Vector2(q.Position.X + o, q.End.Y - o);
			yield return q.End - new Vector2(o, o);
		}
	}

	// =====================================================================
	// OS SOLTOS -- diagramas de verdade montados aqui, com perfis que a ficha nao da
	// =====================================================================
	/// <summary>Onde o pai dos soltos fica na tela, e o fundo liso atras dele (o cartao: e sobre ele que o diagrama mora no jogo).</summary>
	private static readonly Vector2 OndeOSolto = new(40, 44);

	private async Tarefa OsSoltos()
	{
		_palco = new CanvasLayer { Name = "PalcoDoDiagrama", Layer = 100 };
		AddChild(_palco);
		_palco.AddChild(new ColorRect
		{
			Color = Tema.PainelClaro, Position = OndeOSolto - new Vector2(20, 24), Size = new Vector2(640, Altura + 48),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		});

		// O CONTROLE DO OUVIDO: um poligono que se CRUZA (uma gravata: a borda de cima cruza a de baixo), pelo mesmo `DrawPolygon` -- o
		// motor nao o triangula e TEM de logar. (Tres pontos numa reta NAO servem: o triangulador do Godot, quando a conta estrita falha,
		// tenta de novo aceitando triangulo chato, e o poligono sem area passa calado.)
		OuvidoDoDiagrama ouvido = _ouvido!;
		int antes = ouvido.Triangulacoes;
		Vector2 aqui = OndeOSolto + new Vector2(0, Altura + 4);
		var torto = new Control { Position = aqui, Size = new Vector2(30, 10), MouseFilter = Control.MouseFilterEnum.Ignore };
		torto.Draw += () => torto.DrawPolygon([new Vector2(0, 0), new Vector2(10, 10), new Vector2(10, 0), new Vector2(0, 10)],
			[Colors.White, Colors.White, Colors.White, Colors.White]);
		_palco.AddChild(torto);
		bool ouviu = await Ate(() => ouvido.Triangulacoes > antes, 2);
		torto.QueueFree();
		await Desenhados(2);

		// O GOMO SEM AREA -- o centro, uma ponta e o centro de novo: o leque de um eixo em zero -- direto no motor, loga? So NOTA. A
		// producao manda esses triangulos pro motor SEM guarda (medido em 2026-12-01: ele cala; a guarda que havia era equivalente e saiu).
		// Se um dia o motor passar a logar, quem reprova e a S9, pelos soltos; esta nota diz de onde veio.
		int antesDoChato = ouvido.Triangulacoes;
		var chato = new Control { Position = aqui + new Vector2(40, 0), Size = new Vector2(30, 10), MouseFilter = Control.MouseFilterEnum.Ignore };
		chato.Draw += () => chato.DrawPolygon([new Vector2(5, 5), new Vector2(25, 5), new Vector2(5, 5)], [Colors.White, Colors.White, Colors.White]);
		_palco.AddChild(chato);
		bool chatoLogou = await Ate(() => ouvido.Triangulacoes > antesDoChato, 1);
		chato.QueueFree();
		await Desenhados(2);
		Nota("o gomo sem area (centro, ponta, centro) direto no DrawPolygon " + (chatoLogou
			? "LOGA erro de triangulacao: o leque do valor teria de pular o gomo sem area (a S9 reprova nos soltos)"
			: "passa CALADO: o leque do valor vai inteiro pro motor, sem guarda"));
		int depoisDoControle = ouvido.Triangulacoes;

		await OConhecido();
		await OZerado();
		await ONaN();
		await ONegativo();
		await OTamanhoEscrito();

		await Desenhados(3);
		int novos = ouvido.Triangulacoes - depoisDoControle;
		Regua("S9", ouviu && novos == 0, $"o controle logou {antesDoChato - antes} erro(s) de triangulacao; os soltos, {novos}");
	}

	/// <summary>
	/// Monta um solto: oito eixos com os nomes do jogo e os valores dados, numa COLUNA (`VBoxContainer`) de largura dada -- o pai da
	/// pagina tambem e uma coluna, e e ela que estica o filho na largura dela (o diagrama nao pede `ExpandFill`, e nenhuma regua depende
	/// disso). Uma coluna pedida mais estreita que o minimo do filho fica do tamanho do minimo (o motor nao deixa um `Control` menor).
	/// </summary>
	private async System.Threading.Tasks.Task<(VBoxContainer Pai, DiagramaDeAtributos D, bool Assentou)> Montar(float[] valores, float largura)
	{
		var pai = new VBoxContainer { Position = OndeOSolto, Size = new Vector2(largura, Altura), MouseFilter = Control.MouseFilterEnum.Ignore };
		var d = NovoDiagrama(valores);
		pai.AddChild(d);
		_palco!.AddChild(pai);
		bool assentou = await Assentar(d, true, pai, largura);
		return (pai, d, assentou);
	}

	/// <summary>Um diagrama de verdade com os nomes do jogo, os valores dados e o texto de cada valor no medio.</summary>
	private static DiagramaDeAtributos NovoDiagrama(float[] valores)
	{
		var eixos = new DiagramaDeAtributos.Eixo[valores.Length];
		for (int i = 0; i < valores.Length; i++) eixos[i] = new DiagramaDeAtributos.Eixo(Nomes[i], valores[i], $"{valores[i] * 10:0}   (médio)", Tema.Texto);
		return new DiagramaDeAtributos(eixos);
	}

	private async Tarefa Desfazer(Node pai)
	{
		pai.QueueFree();
		await Desenhados(2);
	}

	// ---- S1, S3, S4, S5, S12: um diagrama so, esticado e encolhido ----
	private async Tarefa OConhecido()
	{
		float[] vals = [1f, 0.5f, 0.25f, 0f, 0f, 0.75f, 1f, 0.1f];
		(VBoxContainer pai, DiagramaDeAtributos d, bool assentou) = await Montar(vals, 340);
		if (!Montagem("(solto) o perfil conhecido se desenhou e assentou em 340 px", assentou && d.DesenhosDeTeste > 0, $"{d.DesenhosDeTeste} desenho(s), {d.Size}"))
		{
			await Desfazer(pai);
			return;
		}
		bool fracoes = Enumerable.Range(0, 8).All(i => Math.Abs(d.FracaoDeTeste(i) - vals[i]) <= 0.001f);
		Image? foto = await Foto(() => $"{d.DesenhosDeTeste}|{NaTela(d)}");
		if (foto != null) Salvar(foto, "2-conhecido", NaTela(pai).Grow(14));
		var r = new Roda(d, NaTela(d));
		(bool pontas, string dp) = foto == null ? (false, "sem foto") : Pontas(foto, r, vals, Enumerable.Range(0, 8));
		// O GOMO SEM AREA (os eixos 3 e 4 em zero): no meio dele e a 12 graus pra cada lado, de 6 px ao contorno, nenhum laranja
		int laranjas = 0;
		if (foto != null)
			foreach (float giro in (float[])[-12f, 0f, 12f])
			{
				Vector2 m = r.Meio(3).Rotated(Mathf.DegToRad(giro));
				laranjas += Faixa(foto, r.C, m, Normal(m), 6, 0.9f * r.R, -0.75f, 0.75f).Count(x => RmB(x.Cor) > AlgumLaranja);
			}
		Regua("S1", fracoes && pontas && foto != null && laranjas == 0,
			  $"fracoes {string.Join(" ", Enumerable.Range(0, 8).Select(i => d.FracaoDeTeste(i).ToString("0.000")))}; pontas {dp}; {laranjas} laranja(s) no gomo 3-4");

		// S4 (largo, 600) e S5 (a letra que cresce, no largo)
		bool largo = await Assentar(d, true, pai, 600);
		Rect2 rf = NaTela(pai);
		bool s4Largo = largo && Math.Abs(d.RaioDeTeste - 88f) <= 0.01f && d.PontoNaTelaDeTeste(0, 0).DistanceTo(rf.GetCenter()) <= 0.5f;
		string d4Largo = $"largo: raio {d.RaioDeTeste:0.00}, centro {d.PontoNaTelaDeTeste(0, 0)}, meio do pai {rf.GetCenter()}";
		await ALetraQueCresce(pai, d);

		// S4 (meio-termo, 300): 300 / 2 - 82 = 68
		bool meio = await Assentar(d, true, pai, 300);
		(bool aroMeio, string dMeio) = await AroNaFoto(d, "2-meio", pai);
		Regua("S4", s4Largo && meio && Math.Abs(d.RaioDeTeste - 68f) <= 0.01f && aroMeio,
			  $"{d4Largo}; meio-termo: raio {d.RaioDeTeste:0.00}, {dMeio}");

		// S3 (estreito: o pai pede 240): o diagrama nao fica menor que a LARGURA MINIMA, 284 = 2 x (60 + 82), e o raio e o dela, 60. Sem
		// o minimo ele ficaria com 240 e raio 38 (o aro a 50 px), e as plaquetas se encostariam (a de cima com as diagonais) -- a 284 nao
		const float Pedido = 240f;
		bool estreito = await Assentar(d, true, pai, Pedido);
		// (as larguras e o raio na unidade do controle: a porta do raio nao leva a escala da tela)
		float largura = d.Size.X;
		(bool aroEstreito, string dEstreito) = await AroNaFoto(d, "2-estreito", pai);
		bool lugar = PlaquetasNoLugar(d, true, out string dd);
		bool raio60 = Math.Abs(d.RaioDeTeste - RaioDaLarguraMinima) <= 0.01f;
		Regua("S3", estreito && Math.Abs(largura - LarguraMinima) <= 0.5f && raio60 && aroEstreito && lugar,
			  $"o pai pediu {Pedido:0} e o diagrama tem {largura:0.0} px; raio {d.RaioDeTeste:0.00} (o da largura minima e {RaioDaLarguraMinima}); "
			  + $"{dEstreito}; {dd}");

		// S12: O RAIO SEM PISO -- passo a passo da largura minima ao teto, o raio e a conta (metade - 82, ate 88) e nada mais
		await ORaioPelaConta(pai, d);
		await Desfazer(pai);
	}

	/// <summary>
	/// S12: o raio pela CONTA em cada largura de 284 a 400 px (pela porta; o tamanho e o que o pai deu, e tem de ser o pedido). Na largura
	/// minima a conta ja da 60: um piso de ate 60 nao muda nada que se veja (o diagrama nunca fica mais estreito que 284), e por isso a
	/// regua so pode dizer -- e diz -- que nao ha PISO ACIMA da conta nem DEGRAU entre as larguras (um piso de 64 daria 64 a 284 e 286).
	/// </summary>
	private async Tarefa ORaioPelaConta(VBoxContainer pai, DiagramaDeAtributos d)
	{
		bool ok = true;
		var det = new List<string>();
		// (a minima, um passo de 2 px acima dela, o cartao na janela minima, o meio do caminho, um pixel antes do teto, o teto e alem dele)
		const float Teto = 2 * (RaioDaPagina + FolgaDosLados);
		foreach (float largura in (float[])[LarguraMinima, LarguraMinima + 2, 292f, 320f, Teto - 1, Teto, 400f])
		{
			bool assentou = await Assentar(d, false, pai, largura);
			float tem = d.Size.X, quer =Math.Min(largura / 2 - FolgaDosLados, RaioDaPagina);
			bool certo = assentou && Math.Abs(tem - largura) <= 0.5f && Math.Abs(d.RaioDeTeste - quer) <= 0.01f;
			ok &= certo;
			det.Add($"{largura:0} px: raio {d.RaioDeTeste:0.00}" + (certo ? "" : $" X (a conta da {quer:0.00}; o diagrama tem {tem:0.0} px, assentou {assentou})"));
		}
		Regua("S12", ok, string.Join("; ", det));
	}

	/// <summary>
	/// S11: A LARGURA MINIMA pelo PROPRIO TAMANHO ESCRITO (sem pai que estique): um diagrama solto direto no palco, e o tamanho dele escrito
	/// em 200 x 200. O motor nao deixa um `Control` menor que o minimo dele: o minimo combinado e 284 x 262 e o tamanho fica nele, com o
	/// raio 60. Sem o minimo o diagrama ficaria 200 x 200, com o raio 18.
	/// </summary>
	private async Tarefa OTamanhoEscrito()
	{
		DiagramaDeAtributos d = NovoDiagrama([1f, 0.5f, 0.25f, 0f, 0f, 0.75f, 1f, 0.1f]);
		d.Position = OndeOSolto;
		_palco!.AddChild(d);
		d.Size = new Vector2(200, 200);
		bool assentou = await Assentar(d, true);
		Vector2 minimo = d.GetCombinedMinimumSize(), tamanho = d.Size;
		Regua("S11", assentou && Perto(minimo, new Vector2(LarguraMinima, Altura)) && Perto(tamanho, new Vector2(LarguraMinima, Altura))
					 && Math.Abs(d.RaioDeTeste - RaioDaLarguraMinima) <= 0.01f,
			  $"escrito 200 x 200; o minimo combinado {minimo}, o tamanho {tamanho}, o raio {d.RaioDeTeste:0.00} (assentou {assentou})");
		await Desfazer(d);
	}

	/// <summary>
	/// S5: o valor da plaqueta de CIMA ganha uma letra bem mais comprida. Ela tem de crescer pro tamanho da letra e continuar encostada
	/// pela base no meio (a de cima cresce pros dois lados: crescer so pra direita, do canto de antes, a tiraria do eixo) -- sem ninguem
	/// redimensionar o diagrama. Com a letra de volta, ela volta ao tamanho de antes (o motor so aumenta sozinho, nao diminui).
	/// E AS DOS LADOS (a 2, da direita, e a 6, da esquerda), com uma letra MAIS COMPRIDA QUE A FOLGA do lado delas (no largo de 600 px:
	/// 300 - 88 - 10 = 202 px), nao saem do diagrama: ficam DENTRO dele, encostadas na borda daquele lado e na altura do eixo -- e voltam
	/// pro lugar com a letra de volta. E o aperto em X do `Arrumar`, que na pagina da bancada nao chega a agir (com a ficha recem-criada
	/// as plaquetas dos lados cabem certinho nos 72 px, medido em 2026-12-01) e age com valor de mais digitos e em ingles ("(average)" e
	/// mais largo): sem ele a 2 passaria da borda direita e a 6 comecaria antes do zero.
	/// </summary>
	private async Tarefa ALetraQueCresce(VBoxContainer pai, DiagramaDeAtributos d)
	{
		Label? valor = LetrasDaPlaqueta(d, 0).Valor;
		if (valor == null) { Regua("S5", false, "a plaqueta 0 nao tem o Label do valor"); return; }
		float raio = d.RaioDeTeste;
		Rect2 antes = d.PlaquetaNaTelaDeTeste(0);
		string texto = valor.Text;
		valor.Text = "1234567890   (comprido de proposito)";
		bool assentou = await Assentar(d, false, pai, 600);
		Rect2 grande = d.PlaquetaNaTelaDeTeste(0);
		Vector2 alvo = d.PontoNaTelaDeTeste(0, (raio + FolgaDaPlaqueta) / raio), pede = TamanhoDaLetra(d, 0);
		bool cresceu = assentou && grande.Size.X >= antes.Size.X + 30 && Perto(grande.Size, pede) && Math.Abs(grande.GetCenter().X - alvo.X) <= 0.5f
					   && Math.Abs(grande.End.Y - alvo.Y) <= 0.5f && NaTela(d).Grow(0.5f).Encloses(grande);
		valor.Text = texto;
		bool voltou = await Assentar(d, false, pai, 600);
		Rect2 depois = d.PlaquetaNaTelaDeTeste(0);
		voltou &= Perto(depois.Size, antes.Size) && Perto(depois.Position, antes.Position);

		bool lados = true;
		var dosLados = new List<string>();
		foreach (int i in (int[])[2, 6])
		{
			Label? doLado = LetrasDaPlaqueta(d, i).Valor;
			if (doLado == null) { lados = false; dosLados.Add($"a plaqueta {i} nao tem o Label do valor"); continue; }
			Rect2 a = d.PlaquetaNaTelaDeTeste(i);
			string t = doLado.Text;
			doLado.Text = "1234567890   (comprido de proposito, bem mais que a folga do lado do diagrama)";
			bool pos = await Assentar(d, false, pai, 600);
			Rect2 g = d.PlaquetaNaTelaDeTeste(i), rd = NaTela(d);
			Vector2 ponta = d.PontoNaTelaDeTeste(i, (raio + FolgaDaPlaqueta) / raio), quer = TamanhoDaLetra(d, i);
			// (a folga do lado: da ponta + 10 ate a borda. A letra tem de pedir bem mais que ela -- senao o aperto nao age e a regua nao mede
			// nada -- e bem menos que o diagrama inteiro, pra plaqueta caber nele)
			float folga = i == 2 ? rd.End.X - ponta.X : ponta.X - rd.Position.X;
			bool comprida = quer.X >= folga + 30 && quer.X <= rd.Size.X - 30;
			bool naBorda = Math.Abs(i == 2 ? g.End.X - rd.End.X : g.Position.X - rd.Position.X) <= 0.5f;
			bool dentro = pos && comprida && Perto(g.Size, quer) && rd.Grow(0.5f).Encloses(g) && naBorda && Math.Abs(g.GetCenter().Y - ponta.Y) <= 0.5f;
			doLado.Text = t;
			bool devolta = await Assentar(d, false, pai, 600);
			Rect2 dps = d.PlaquetaNaTelaDeTeste(i);
			devolta &= Perto(dps.Size, a.Size) && Perto(dps.Position, a.Position);
			lados &= dentro && devolta;
			dosLados.Add($"a {i}: {g} no diagrama {rd} (a letra pede {quer.X:0}, a folga do lado e {folga:0}; assentou {pos}); de volta {dps} (era {a})");
		}
		Regua("S5", cresceu && voltou && lados, $"antes {antes}; com a letra comprida {grande} (a letra pede {pede}, a base em {alvo}); de volta {depois}; "
											   + "DOS LADOS: " + string.Join("; ", dosLados));
	}

	/// <summary>A foto de um solto (salva com o nome), e o aro azul nela a raio + 12 numa direcao entre dois eixos livre de plaqueta.</summary>
	private async System.Threading.Tasks.Task<(bool, string)> AroNaFoto(DiagramaDeAtributos d, string nome, VBoxContainer pai)
	{
		Image? foto = await Foto(() => $"{d.DesenhosDeTeste}|{NaTela(d)}");
		if (foto == null) return (false, "sem foto");
		Salvar(foto, nome, NaTela(pai).Grow(14));
		var r = new Roda(d, NaTela(d));
		int k = Entre(r, r.R + Aro);
		if (k < 0) return (false, "nenhuma direcao livre de plaqueta no aro");
		Color azul = Pixel(foto, r.C + r.Meio(k) * (r.R + Aro));
		return (azul.B > 0.6f && azul.B > azul.R + 0.4f, $"aro a {r.R + Aro:0.0} px entre {k} e {(k + 1) % r.N}: {Rgb(azul)}");
	}

	// ---- S2, S7 ----
	private async Tarefa OZerado()
	{
		(VBoxContainer pai, DiagramaDeAtributos d, bool assentou) = await Montar(new float[8], 340);
		Image? foto = assentou ? await Foto(() => $"{d.DesenhosDeTeste}|{NaTela(d)}") : null;
		if (!Montagem("(solto) o zerado se desenhou, assentou e saiu na foto", foto != null && d.DesenhosDeTeste > 0, $"{d.DesenhosDeTeste} desenho(s)"))
		{
			await Desfazer(pai);
			return;
		}
		Salvar(foto!, "2-zerado", NaTela(pai).Grow(14));
		var r = new Roda(d, NaTela(d));
		int laranjas = LaranjaDentro(foto!, r);
		Regua("S2", Enumerable.Range(0, 8).All(i => d.FracaoDeTeste(i) == 0f) && laranjas == 0,
			  $"fracoes {string.Join(" ", Enumerable.Range(0, 8).Select(i => d.FracaoDeTeste(i).ToString("0.###")))}; {laranjas} pixel(s) laranja no disco de 0,9 raio");

		// S7: sem valor nenhum, a grade inteira esta a mostra
		Vector2[] semValor = r.Valor(new float[8]);
		var det = new List<string>();
		bool ok = true;
		for (int i = 0; i < r.N; i++)
		{
			// (a 0,6 do raio: a 8,8 px do anel de 50% e a 13,2 do de 75%, com raio 88)
			bool medido = RaioNaFoto(foto!, r, i, 0.6f * r.R, semValor, out bool claro, out string dr);
			ok &= medido && claro;
			if (!medido || !claro) det.Add(medido ? dr + " X" : $"raio {i} tapado");
		}
		foreach (float g in Grade)
		{
			bool medido = AnelNaFoto(foto!, r, g, semValor, out bool claro, out string da);
			ok &= medido && claro;
			det.Add(medido ? da : $"{g:P0}: tapado");
		}
		// NENHUM ANEL ENTRE OS ANEIS: no meio entre dois deles (e entre o de 75% e o contorno), a linha e o preto
		foreach (float g in EntreOsAneis)
		{
			// (o meio do lado do octogono fica a cos(22,5 graus) = 0,924 do vertice; +-3 px de folga pra plaqueta)
			int k = Entre(r, 0.924f * g * r.R - 3, 0.924f * g * r.R + 3);
			if (k < 0) { ok = false; det.Add($"entre aneis {g:P1}: tapado"); continue; }
			Vector2 m = r.Meio(k), a = r.Em(k, g), b = r.Em((k + 1) % r.N, g), e = (b - a).Normalized();
			double luz = Luz(Faixa(foto!, r.C + m * AteOSegmento(r.C, m, a, b), e, Normal(e), -1.5f, 1.5f, -0.75f, 0.75f));
			// (o preto do poligono e luz 0,02; um anel ali, mesmo no pixel mais longe, passaria de 0,08)
			bool preto = luz < 0.07;
			ok &= preto;
			det.Add($"entre aneis {g:P1}: luz {luz:0.000}" + (preto ? "" : " X"));
		}
		Regua("S7", ok, string.Join("; ", det));
		await Desfazer(pai);
	}

	// ---- S6 ----
	/// <summary>
	/// S6: UM NaN na ficha. O que se exige e o que nao tem duas leituras: o jogo segue, o diagrama se desenha, toda fracao e um numero
	/// entre 0 e 1, a do NaN e 0, e na foto a ponta dele fica no centro. O que acontece com os OUTROS eixos (hoje todos vao a zero, porque
	/// `Math.Max` com NaN da NaN) a regua nao trava: so anota -- e um achado, e a producao pode mudar.
	/// </summary>
	private async Tarefa ONaN()
	{
		(VBoxContainer pai, DiagramaDeAtributos d, bool assentou) = await Montar([1f, float.NaN, 0.5f, 0.25f, 1f, 0.75f, 0.5f, 0.25f], 340);
		Image? foto = assentou ? await Foto(() => $"{d.DesenhosDeTeste}|{NaTela(d)}") : null;
		if (foto != null) Salvar(foto, "2-nan", NaTela(pai).Grow(14));
		float[] porta = [.. Enumerable.Range(0, 8).Select(d.FracaoDeTeste)];
		bool fracoes = porta.All(f => f is >= 0f and <= 1f) && porta[1] == 0f;
		// (a folga da ponta sai das vizinhas que a producao desenha; a ponta medida e a do NaN, que tem de estar no centro)
		float[] fr = [.. porta.Select(f => float.IsFinite(f) ? f : 0f)];
		fr[1] = 0f;
		(bool noCentro, string dp) = foto == null ? (false, "sem foto") : Pontas(foto, new Roda(d, NaTela(d)), fr, [1]);
		Regua("S6", foto != null && d.DesenhosDeTeste > 0 && fracoes && noCentro,
			  $"{d.DesenhosDeTeste} desenho(s); fracoes {string.Join(" ", porta.Select(f => f.ToString("0.###")))}; a ponta do NaN (eixo {dp})");
		if (porta.All(f => f == 0f)) Nota("com um NaN na ficha TODAS as fracoes vao a zero: o diagrama inteiro some por um atributo (achado)");
		await Desfazer(pai);
	}

	// ---- S8 ----
	private async Tarefa ONegativo()
	{
		float[] vals = [1f, -0.5f, 1f, 1f, 1f, 1f, 1f, 1f];
		(VBoxContainer pai, DiagramaDeAtributos d, bool assentou) = await Montar(vals, 340);
		Image? foto = assentou ? await Foto(() => $"{d.DesenhosDeTeste}|{NaTela(d)}") : null;
		float[] quer = [.. vals.Select(x => Math.Max(x, 0f))];
		(bool pontas, string dp) = foto == null ? (false, "sem foto") : Pontas(foto, new Roda(d, NaTela(d)), quer, Enumerable.Range(0, 8));
		if (foto != null) Salvar(foto, "2-negativo", NaTela(pai).Grow(14));
		Regua("S8", d.FracaoDeTeste(1) == 0f && Enumerable.Range(0, 8).All(i => Math.Abs(d.FracaoDeTeste(i) - quer[i]) <= 0.001f) && pontas,
			  $"fracao do negativo {d.FracaoDeTeste(1):0.###}; pontas {dp}");
		await Desfazer(pai);
	}

	/// <summary>Quantos pixels com algum laranja (R - B > 0,1) ha no disco de 0,9 raio em volta do centro, fora das plaquetas.</summary>
	private int LaranjaDentro(Image foto, Roda r)
	{
		float raio = 0.9f * r.R;
		return Faixa(foto, r.C, Vector2.Right, Vector2.Down, -raio, raio, -raio, raio)
			.Count(x => x.T * x.T + x.S * x.S <= raio * raio && r.Livre(r.C + new Vector2(x.T, x.S)) && RmB(x.Cor) > AlgumLaranja);
	}

	// =====================================================================
	// A RODA MEDIDA -- tudo pela porta `PontoNaTelaDeTeste`
	// =====================================================================
	/// <summary>
	/// O DIAGRAMA VISTO PELAS PORTAS: o centro (fracao 0), o raio (a ponta do eixo 0 a fracao 1), a direcao medida de cada eixo e as
	/// plaquetas, em pixels da tela; e a AREA que a foto deixa ler (o controle, cortado pelo recorte da pagina).
	/// </summary>
	private sealed class Roda
	{
		public readonly DiagramaDeAtributos D;
		public readonly Vector2 C;
		public readonly float R;
		public readonly Vector2[] Dir;
		public readonly Rect2[] Plaquetas;
		public readonly Rect2 Area;

		public Roda(DiagramaDeAtributos d, Rect2 area)
		{
			D = d;
			C = d.PontoNaTelaDeTeste(0, 0);
			R = C.DistanceTo(d.PontoNaTelaDeTeste(0, 1));
			Dir = [.. Enumerable.Range(0, d.EixosDeTeste).Select(i => (d.PontoNaTelaDeTeste(i, 1) - C).Normalized())];
			Plaquetas = [.. Enumerable.Range(0, d.EixosDeTeste).Select(d.PlaquetaNaTelaDeTeste)];
			Area = area;
		}

		public int N => Dir.Length;

		/// <summary>O ponto do eixo `i` a `f` do raio, pela porta.</summary>
		public Vector2 Em(int i, float f) => D.PontoNaTelaDeTeste(i, f);

		/// <summary>A direcao do meio entre o eixo `k` e o seguinte (a 22,5 graus de cada um).</summary>
		public Vector2 Meio(int k) => (Dir[k] + Dir[(k + 1) % N]).Normalized();

		/// <summary>O ponto pode ser lido: dentro da area e a mais de 2 px de toda plaqueta.</summary>
		public bool Livre(Vector2 p) => Area.HasPoint(p) && !Plaquetas.Any(q => q.Grow(2).HasPoint(p));

		/// <summary>O poligono do valor que estas fracoes desenham (a conta da ficha, nao a da producao).</summary>
		public Vector2[] Valor(float[] fr) => [.. Enumerable.Range(0, N).Select(i => Em(i, fr[i]))];
	}

	/// <summary>A primeira direcao entre dois eixos em que todas as distancias dadas (a partir do centro) caem fora de plaqueta. -1 se nenhuma.</summary>
	private static int Entre(Roda r, params float[] distancias)
	{
		for (int k = 0; k < r.N; k++)
		{
			Vector2 m = r.Meio(k);
			if (distancias.All(s => r.Livre(r.C + m * s))) return k;
		}
		return -1;
	}

	/// <summary>Quanto se anda do centro, na direcao `m`, ate cruzar o segmento a-b (0 se ele e um ponto, ou nao e cruzado).</summary>
	private static float AteOSegmento(Vector2 c, Vector2 m, Vector2 a, Vector2 b)
	{
		Vector2 e = b - a;
		float den = m.Cross(e);
		if (Math.Abs(den) < 1e-6f) return 0f;
		float t = (a - c).Cross(e) / den, u = (a - c).Cross(m) / den;
		return u is >= -0.001f and <= 1.001f && t >= 0 ? t : 0f;
	}

	private static float DistanciaAoSegmento(Vector2 p, Vector2 a, Vector2 b) => p.DistanceTo(Geometry2D.GetClosestPointToSegment(p, a, b));

	private static float DistanciaAoRetangulo(Vector2 p, Rect2 r)
	{
		float dx = Math.Max(Math.Max(r.Position.X - p.X, 0), p.X - r.End.X), dy = Math.Max(Math.Max(r.Position.Y - p.Y, 0), p.Y - r.End.Y);
		return MathF.Sqrt(dx * dx + dy * dy);
	}

	/// <summary>Fora do poligono do valor e a pelo menos `folga` px de toda borda dele.</summary>
	private static bool ForaDoValor(Vector2 p, Vector2[] valor, float folga) =>
		!Geometry2D.IsPointInPolygon(p, valor) && OutrasBordas(valor, -1).All(s => DistanciaAoSegmento(p, s.A, s.B) >= folga);

	/// <summary>As bordas do poligono do valor, menos a de indice `fora`.</summary>
	private static IEnumerable<(Vector2 A, Vector2 B)> OutrasBordas(Vector2[] valor, int fora) =>
		Enumerable.Range(0, valor.Length).Where(k => k != fora).Select(k => (valor[k], valor[(k + 1) % valor.Length]));

	private static Vector2 Normal(Vector2 dir) => new(-dir.Y, dir.X);

	// =====================================================================
	// A ARVORE
	// =====================================================================
	private static bool NoLugar(MenuJogo menu) => menu.Visible && MenuJogo.Aberto && menu.Offset == Vector2.Zero;

	private static IEnumerable<Node> Todos(Node raiz)
	{
		yield return raiz;
		foreach (Node f in raiz.GetChildren())
			foreach (Node n in Todos(f)) yield return n;
	}

	private static Button? Botao(Node raiz, string texto) =>
		Todos(raiz).OfType<Button>().FirstOrDefault(b => b.IsVisibleInTree() && string.Equals(b.Text, texto, StringComparison.OrdinalIgnoreCase));

	private static PanelContainer? CartaoPorTitulo(Node pg, string titulo) =>
		Todos(pg).OfType<PanelContainer>().FirstOrDefault(p => p.IsVisibleInTree() && p.HasMeta("cartao") && p.GetMeta("titulo").AsString() == titulo);

	/// <summary>A coluna (a `VBoxContainer` com o metadado `linha`) da plaqueta que e o filho `i` do diagrama.</summary>
	private static VBoxContainer? ColunaDaPlaqueta(DiagramaDeAtributos d, int i) =>
		i < d.GetChildCount() && d.GetChild(i) is PanelContainer p && p.GetChildCount() > 0 && p.GetChild(0) is VBoxContainer v && v.HasMeta("linha") ? v : null;

	private static (Label? Nome, Label? Valor) LetrasDaPlaqueta(DiagramaDeAtributos d, int i)
	{
		VBoxContainer? v = ColunaDaPlaqueta(d, i);
		return v == null ? (null, null) : (v.GetChildOrNull<Label>(0), v.GetChildOrNull<Label>(1));
	}

	/// <summary>A letra da plaqueta: no tamanho pedido e centrada.</summary>
	private static bool Letra(Label l, int tamanho) => l.GetThemeFontSize("font_size") == tamanho && l.HorizontalAlignment == HorizontalAlignment.Center;

	private static string DaLetra(Label l) => $"{l.GetThemeFontSize("font_size")} px {l.HorizontalAlignment} {Rgb(l.GetThemeColor("font_color"))}";

	/// <summary>
	/// ESPERA O DIAGRAMA ASSENTAR: o tamanho, as plaquetas e o contador de desenhos iguais por dois quadros desenhados seguidos -- e, com
	/// `redesenha`, pelo menos um desenho novo desde a chamada. Ate 3 s. Com um pai, a largura pedida e escrita nele, e o diagrama tem de
	/// ter a largura que o pai FICOU (nao a pedida: o pai nao desce do minimo do filho, e quem cobra a largura e a regua, nao esta espera).
	/// </summary>
	private async System.Threading.Tasks.Task<bool> Assentar(DiagramaDeAtributos d, bool redesenha, VBoxContainer? pai = null, float largura = 0)
	{
		if (pai != null) pai.Size = new Vector2(largura, Altura);
		int desenhos = redesenha && d.DesenhosDeTeste > 0 && pai != null ? d.DesenhosDeTeste : 0;
		string antes = "";
		int iguais = 0;
		double fim = Agora + 3;
		while (Agora < fim)
		{
			await Desenhados(1);
			// (o diagrama da pagina morre quando ela remonta: nao assenta, e quem chamou diz o porque)
			if (!IsInstanceValid(d) || !d.IsInsideTree()) return false;
			string agora = $"{d.Size}|{d.DesenhosDeTeste}|" + string.Join(",", Enumerable.Range(0, d.EixosDeTeste).Select(i => d.PlaquetaNaTelaDeTeste(i)));
			iguais = agora == antes ? iguais + 1 : 0;
			antes = agora;
			bool tamanho = pai == null || Math.Abs(d.Size.X - pai.Size.X) <= 0.5f;
			if (iguais >= 2 && tamanho && (!redesenha || d.DesenhosDeTeste > desenhos)) return true;
		}
		return false;
	}

	// =====================================================================
	// AS CONTAS DA FICHA
	// =====================================================================
	/// <summary>A media dos oito na ordem da roda, em float, como a montagem da aba a faz.</summary>
	private static float Media(float[] v)
	{
		float soma = 0;
		foreach (float x in v) soma += x;
		return soma / Math.Max(v.Length, 1);
	}

	/// <summary>A regra do `ui_qual()` do original (HtmlUI.dm:87-96), refeita aqui: 20% acima da media e alto, 20% abaixo e baixo.</summary>
	private static (string, Color) Qualidade(float v, float media) =>
		v >= media * 1.2f ? ("alto", Tema.Bom) : v <= media * 0.8f ? ("baixo", Tema.Perigo) : ("médio", Tema.Texto);

	/// <summary>A fracao de cada eixo: o valor contra o maior (0 com a ficha zerada).</summary>
	private static float[] Fracoes(float[] v)
	{
		float maior = v.Max();
		return [.. v.Select(x => maior > 0 ? Math.Clamp(x / maior, 0f, 1f) : 0f)];
	}

	// =====================================================================
	// A FOTO
	// =====================================================================
	/// <summary>
	/// A FOTO FIRME: tres quadros desenhados depois do que se mexeu, e uma foto cujo quadro tem a mesma assinatura de antes e depois dele
	/// (a ficha chega a 5 Hz no meio de qualquer espera).
	/// </summary>
	private async System.Threading.Tasks.Task<Image?> Foto(Func<string> assinatura)
	{
		await Desenhados(3);
		Image? img = null;
		for (int tentativa = 0; tentativa < 10; tentativa++)
		{
			string antes = assinatura();
			await Quadros(1);
			img = Tela();
			if (assinatura() == antes) break;
		}
		return img;
	}

	/// <summary>A foto de MEDIR da pagina: com o HUD e o chat escondidos (eles desenham por cima do canto do menu), e de volta no fim.</summary>
	private async System.Threading.Tasks.Task<Image?> FotoLimpa(Func<string> assinatura)
	{
		Mostrar(false);
		try { return await Foto(assinatura); }
		finally { Mostrar(true); }
	}

	private static void Mostrar(bool aVista)
	{
		if (Hud.Instancia is { } hud && IsInstanceValid(hud)) hud.Visible = aVista;
		if (Chat.Instancia is { } chat && IsInstanceValid(chat)) chat.Visible = aVista;
	}

	private Image? Tela()
	{
		Image? img = GetViewport()?.GetTexture()?.GetImage();
		if (img == null || img.IsEmpty()) return null;
		img.Convert(Image.Format.Rgba8);
		return img;
	}

	/// <summary>O quadro inteiro, e o recorte dado ampliado 3x (vizinho mais proximo: nao inventa cor).</summary>
	private void Salvar(Image img, string nome, Rect2 recorte)
	{
		string cheia = ProjectSettings.GlobalizePath($"user://ddiagrama-{nome}.png");
		img.SavePng(cheia);
		if (NaFoto(img, recorte) is { Size: { X: > 0, Y: > 0 } } r)
		{
			Image parte = img.GetRegion(r);
			parte.Resize(parte.GetWidth() * 3, parte.GetHeight() * 3, Image.Interpolation.Nearest);
			parte.SavePng(ProjectSettings.GlobalizePath($"user://ddiagrama-{nome}-diagrama.png"));
		}
		Nota($"foto {cheia} (+ o recorte ampliado 3x)");
	}

	// =====================================================================
	// AS CONTAS DE PIXEL
	// =====================================================================
	/// <summary>Um `Control` na tela (pixel da janela, ja com a escala).</summary>
	private static Rect2 NaTela(Control c)
	{
		Transform2D t = c.GetGlobalTransformWithCanvas();
		Vector2 a = t * Vector2.Zero, b = t * c.Size;
		return new Rect2(a, b - a);
	}

	/// <summary>O fator da foto sobre a tela (a janela pode nao ser 1280x720) -- o do `RoboDaCutscene.TrechoDaBarraDeKi`.</summary>
	private Vector2 Fator(Image img)
	{
		Vector2 visivel = GetViewport().GetVisibleRect().Size;
		return new Vector2(img.GetWidth() / visivel.X, img.GetHeight() / visivel.Y);
	}

	private Rect2I NaFoto(Image img, Rect2 tela)
	{
		Vector2 k = Fator(img);
		int x0 = Math.Clamp((int)Math.Floor(tela.Position.X * k.X), 0, img.GetWidth()), y0 = Math.Clamp((int)Math.Floor(tela.Position.Y * k.Y), 0, img.GetHeight());
		int x1 = Math.Clamp((int)Math.Ceiling(tela.End.X * k.X), 0, img.GetWidth()), y1 = Math.Clamp((int)Math.Ceiling(tela.End.Y * k.Y), 0, img.GetHeight());
		return new Rect2I(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
	}

	/// <summary>Como <see cref="NaFoto"/>, arredondando PRA DENTRO: so os pixels inteiros do retangulo.</summary>
	private Rect2I NaFotoDentro(Image img, Rect2 tela)
	{
		Vector2 k = Fator(img);
		int x0 = (int)Math.Ceiling(tela.Position.X * k.X), y0 = (int)Math.Ceiling(tela.Position.Y * k.Y);
		int x1 = (int)Math.Floor(tela.End.X * k.X), y1 = (int)Math.Floor(tela.End.Y * k.Y);
		return new Rect2I(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
	}

	private Color Pixel(Image img, Vector2 tela)
	{
		Vector2 k = Fator(img);
		return img.GetPixel(Math.Clamp((int)(tela.X * k.X), 0, img.GetWidth() - 1), Math.Clamp((int)(tela.Y * k.Y), 0, img.GetHeight() - 1));
	}

	/// <summary>
	/// OS PIXELS DE UMA FAIXA: os da foto cujo CENTRO (em pixels da tela) cai em `a + dir x t + n x s`, com t de t0 a t1 e s de s0 a s1 --
	/// e o t e o s de cada um. E a leitura de uma linha fina sem depender de onde ela cai dentro do pixel.
	/// </summary>
	private List<(float T, float S, Color Cor)> Faixa(Image img, Vector2 a, Vector2 dir, Vector2 n, float t0, float t1, float s0, float s1)
	{
		Vector2 k = Fator(img);
		Vector2[] cantos = [a + dir * t0 + n * s0, a + dir * t0 + n * s1, a + dir * t1 + n * s0, a + dir * t1 + n * s1];
		int x0 = Math.Max(0, (int)Math.Floor(cantos.Min(p => p.X) * k.X) - 1), x1 = Math.Min(img.GetWidth() - 1, (int)Math.Ceiling(cantos.Max(p => p.X) * k.X) + 1);
		int y0 = Math.Max(0, (int)Math.Floor(cantos.Min(p => p.Y) * k.Y) - 1), y1 = Math.Min(img.GetHeight() - 1, (int)Math.Ceiling(cantos.Max(p => p.Y) * k.Y) + 1);
		var saida = new List<(float, float, Color)>();
		for (int y = y0; y <= y1; y++)
			for (int x = x0; x <= x1; x++)
			{
				Vector2 q = new Vector2((x + 0.5f) / k.X, (y + 0.5f) / k.Y) - a;
				float t = q.Dot(dir), s = q.Dot(n);
				if (t >= t0 && t <= t1 && s >= s0 && s <= s1) saida.Add((t, s, img.GetPixel(x, y)));
			}
		return saida;
	}

	/// <summary>Os pixels com centro a ate `meio` px (em cada eixo) de um ponto: o 3x3 com 1, o 4x4 com 1,5.</summary>
	private List<Color> Quadrado(Image img, Vector2 p, float meio) =>
		[.. Faixa(img, p, Vector2.Right, Vector2.Down, -meio, meio, -meio, meio).Select(x => x.Cor)];

	private static double Luz(List<(float T, float S, Color Cor)> faixa) => faixa.Count == 0 ? double.NaN : faixa.Max(x => Lum(x.Cor));

	private static Color Media(List<Color> cores)
	{
		if (cores.Count == 0) return Colors.Black;
		return new Color(cores.Average(c => c.R), cores.Average(c => c.G), cores.Average(c => c.B));
	}

	private static int Contar(Image img, Rect2I r, Func<Color, bool> cor)
	{
		int n = 0;
		for (int y = Math.Max(r.Position.Y, 0); y < Math.Min(r.End.Y, img.GetHeight()); y++)
			for (int x = Math.Max(r.Position.X, 0); x < Math.Min(r.End.X, img.GetWidth()); x++)
				if (cor(img.GetPixel(x, y))) n++;
		return n;
	}

	/// <summary>A cor mais frequente de um retangulo da foto, e que fracao dele ela ocupa (a do `RoboDasAbas`).</summary>
	private static (Color, float) Moda(Image img, Rect2I r)
	{
		var conta = new Dictionary<uint, int>();
		int total = 0;
		for (int y = Math.Max(0, r.Position.Y); y < Math.Min(img.GetHeight(), r.End.Y); y++)
			for (int x = Math.Max(0, r.Position.X); x < Math.Min(img.GetWidth(), r.End.X); x++)
			{
				uint chave = img.GetPixel(x, y).ToRgba32();
				conta[chave] = conta.GetValueOrDefault(chave) + 1;
				total++;
			}
		if (total == 0) return (Colors.Black, 0);
		(uint c, int vezes) = conta.MaxBy(kv => kv.Value);
		return (new Color(c), vezes / (float)total);
	}

	private static double Lum(Color c) => 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
	private static float RmB(Color c) => c.R - c.B;
	private static float Distancia(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
	private static bool Perto(Vector2 a, Vector2 b) => Math.Abs(a.X - b.X) <= 0.5f && Math.Abs(a.Y - b.Y) <= 0.5f;
	private static string Rgb(Color c) => $"({(int)(c.R * 255)},{(int)(c.G * 255)},{(int)(c.B * 255)})";

	// AS CORES DAS LETRAS (o miolo do traco, sobre a chapa azul-escura): o nome f3e07a, o alto 5fc46a, o baixo e05a4a, o medio e6e9f2 --
	// cada teste aceita a cor a ~70% (80% no claro) sobre a chapa e recusa as outras tres.
	private static bool Amarelo(Color c) => c.R > 0.75f && c.G > 0.7f && c.B < 0.65f;
	private static bool Verde(Color c) => c.G > 0.55f && c.G > c.R + 0.25f && c.G > c.B + 0.2f;
	private static bool Vermelho(Color c) => c.R > 0.6f && c.R > c.G + 0.3f && c.R > c.B + 0.3f;
	private static bool Claro(Color c) => c.R > 0.7f && c.G > 0.7f && c.B > 0.7f && Espalhamento(c) < 0.1f;

	/// <summary>O quanto os tres canais se afastam um do outro (0 = cinza).</summary>
	private static float Espalhamento(Color c) => Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));

	/// <summary>Dois segundos seguidos sem clima ativo, ate 10 s (a do `RoboDaLava`).</summary>
	private async Tarefa EsperarOCeuLimpo()
	{
		int limpos = 0;
		for (int i = 0; i < 20 && limpos < 4; i++)
		{
			limpos = World.Instancia?.TempoQueFaz is { Ativo: true } ? 0 : limpos + 1;
			await Segundos(0.5);
		}
	}

	// =====================================================================
	// AS ESPERAS
	// =====================================================================
	private async Tarefa Quadros(int n)
	{
		for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	/// <summary>Espera N quadros DESENHADOS (a tela pode pular desenho num quadro de processo).</summary>
	private async Tarefa Desenhados(int n)
	{
		long alvo = Engine.GetFramesDrawn() + n;
		while (Engine.GetFramesDrawn() < alvo) await Quadros(1);
	}

	private async Tarefa Segundos(double s)
	{
		double fim = Agora + s;
		while (Agora < fim) await Quadros(1);
	}

	private async System.Threading.Tasks.Task<bool> Ate(Func<bool> cond, double segundos)
	{
		double fim = Agora + segundos;
		while (Agora < fim)
		{
			if (cond()) return true;
			await Quadros(1);
		}
		return cond();
	}
}
