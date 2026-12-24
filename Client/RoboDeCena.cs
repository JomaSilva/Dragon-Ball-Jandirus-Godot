using Godot;
using Jandirus.Core.Forms;

namespace Jandirus.Client;

/// <summary>
/// BANCADA DE OLHAR A CINEMATICA (`--diagcena`). Ela roda a cena de VERDADE, no relogio da engine,
/// e TIRA FOTO ao longo dela -- e conta, quadro a quadro, o que esta na tela.
///
/// ============================ POR QUE ELA EXISTE, SEPARADA DO `--diagforma` ============================
/// O `--diagforma` ja tranca o ROTEIRO: uma cratera por cena, no beat que assume, nenhuma poeira
/// antes dela, zero pedido a `PoeiraDeEstrago`, chao solto do inicio ao fim. Cinco mil linhas
/// verdes. Mas as quatro perguntas desta rodada sao do dono e sao sobre a TELA:
///
///   1. *"tem transformacao q estao criando a cratera no meio da cinematica"* -- a cratera
///      APARECEU no fim? Nao "o beat esta no lugar certo": apareceu.
///   2. *"o ssj1 na cinematica da primeira vez deveria fazer raios cairem durante TODA a
///      cinematica"* -- caiu raio do comeco ao fim, e na REGIAO?
///   3. *"aumente a area ... pq ta mt perto do personagem e dura mt pouco"* -- quantas pedras ha
///      na tela, e a que distancia?
///   4. *"uns quadrados marrons caindo ... TIRE esse efeito"* -- e o unico pedido que e uma
///      AUSENCIA, e ausencia e o que passa despercebido numa bancada de numero verde.
///
/// A casa ja pagou por essa diferenca duas vezes, e esta escrito nos dois lugares: *"uniform
/// escrito nao e pixel desenhado"* (`RoboDeForma.Fotografar`) e a tira da colada, que saiu verde
/// enquanto o dono via brilho cinza em camera lenta. Entao aqui nada e perguntado ao roteiro: o
/// que conta e o que esta PLANTADO na arvore e o que esta no PNG.
/// ====================================================================================================
///
/// ============================ O QUE ELA RODA, E POR QUE ESTAS TRES ============================
///   * `ssj1` -- a estreia. E a unica cena do jogo com <see cref="Cinematica.OCeuDescarrega"/>, ou
///     seja e onde as perguntas 1, 2 e 3 se respondem juntas.
///   * `legendary` -- a de RAIVA. `Catalogo.NasceDaRaiva` e verdadeiro nela, entao a cratera tem
///     que sair na folha GRANDE (`big crater.tres`) e nao na pequena. E a unica maneira de
///     distinguir "a cratera caiu na hora" de "a cratera caiu na hora e virou a outra".
///   * `ssg` -- uma DIVINA, e de proposito uma das tres que NAO tinha cratera nenhuma antes deste
///     passe (o ritual). Se o funil da cratera nao alcancasse as cenas que nunca a pediram, e aqui
///     que apareceria.
/// ==============================================================================================
///
/// COMO RODAR (precisa de JANELA -- no headless o `GetImage` volta vazio e nao ha foto nenhuma):
///     Godot --path . --host --rede 7937 --kiteste --bpteste 3000000 --diagcena \
///           --raca Saiyan --nome Zx --conta &lt;NOVA&gt;
///
/// As fotos saem em `user://cena-*.png`, uma por instante agendado, TELA INTEIRA -- e a tela
/// inteira e o enquadramento certo aqui, ao contrario das outras bancadas de foto: pedra a seis
/// tiles e raio caindo no ceu nao cabem num recorte de cabeca.
/// </summary>
public partial class RoboDeCena : Node
{
	private static GameClient? C => GameClient.Instance;

	private Node2D? Corpo => GetTree().Root.FindChild("LocalPlayer", true, false) as Node2D;

	private World? Mundo => GetTree().Root.FindChild("World", true, false) as World;

	private static void Nota(string linha) => GD.Print("[cena] " + linha);

	private readonly List<string> _falhas = [];

	private void Conferir(bool ok, string oque)
	{
		Nota((ok ? "  ok   " : "  FALHA") + "  " + oque);
		if (!ok) _falhas.Add(oque);
	}

	// =====================================================================
	// O ROTEIRO
	// =====================================================================
	/// <summary>Ver o cabecalho pra por que sao estas tres.</summary>
	private static readonly string[] Roteiro = ["ssj1", "legendary", "ssg"];

	private int _cenaAtual;

	/// <summary>0 preparo, 1 comeca, 2 rodando, 3 entre cenas.</summary>
	private int _estado;

	private double _espera = 2.5;
	private double _t;
	private bool _acabou;

	// ---- o que se mede DENTRO de uma cena ----
	private Transformacao? _cena;
	private double _dur, _assume;
	private readonly List<double> _agenda = [];
	private int _agendaProx;
	private int _foto;

	private int _poeiraAntes;
	private double _primeiraCratera = -1, _primeiraFumaca = -1, _ultimaPedra = -1, _primeiraPedra = -1;
	private int _pedrasPico, _craterasPico, _fumacaPico, _particulasPico;
	private float _pedraPerto = float.MaxValue, _pedraLonge;
	private int _quadros, _quadrosComPedra;
	private bool _crateraGrande;

	public override void _Process(double delta)
	{
		if (_acabou) return;

		// ESTE MUNDO E MEU? Copiado do `RoboDeOlhada:104` e pelo mesmo motivo escrito la: com a porta
		// tomada o `--host` nao vira servidor nenhum e o cliente entra no mundo DA OUTRA SESSAO -- e
		// esta bancada transforma o corpo tres vezes, com cratera e tremor de camera, na tela de quem
		// estiver jogando ali. Ha outra sessao editando este repo agora.
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--host") >= 0
			&& Jandirus.Server.GameServer.Instance is { Running: false })
		{
			_acabou = true;
			GD.PrintErr("[cena] RECUSADO: subi com `--host` mas a porta ja estava tomada -- este mundo "
					  + "e de outra sessao. Nada foi forcado. Suba com `--rede <outra porta>`.");
			return;
		}

		if (C is not { Connected: true } || Corpo is null) return;

		// A AMOSTRAGEM CORRE ANTES DA MAQUINA DE PASSOS, e todo quadro: as perguntas do dono sao sobre
		// o que dura ("do inicio ao fim") e sobre o que e raro (o raio a cada 1..2 s). Uma medida so
		// nos instantes agendados nao distingue "sumiu" de "nao calhou".
		if (_filmar && _estado == 4)
		{
			FilmarEnrage();
			return;
		}
		if (_estado == 2) Amostrar();

		_t += delta;
		if (_t < _espera) return;
		_t = 0;

		switch (_estado)
		{
			case 0: Preparar(); break;
			case 1: Comecar(); break;
			case 2: Fotografar(); break;
			default: Entre(); break;
		}
	}

	// =====================================================================
	// 1. PREPARAR
	// =====================================================================
	private void Preparar()
	{
		if (!_preparado)
		{
			_preparado = true;

			// ============================ MEIO-DIA, E ELE E O CONSERTO E NAO O ZELO ============================
			// Um dia dura 24 minutos (`Ceu.SegundosPorDia`), entao "vai anoitecer no meio da rodada" e uma
			// rodada em cada duas -- e ja produziu relatorio errado nesta casa: o `RoboDeOlhada.Preparar`
			// conta a vez em que o mesmo dourado mediu quase preto e a `--diagforma` conta a vez em que a
			// neve da nevasca foi lida como faisca. As duas coisas que estas fotos vem julgar -- raio no
			// ceu e pedra no chao -- sao pontos claros num fundo, exatamente o que a noite e a neve
			// falsificam.
			// ==============================================================================================
			C?.SendVerbo("admin_meio_dia");
			C?.SendVerbo("admin_clima", "Neblina|0.05");

			// (2026-11-17, o pedido 237) NENHUM BICHO NOVO DAQUI EM DIANTE (a chave do `--semfauna`, devolvida no fim): o servidor
			// repoe a fauna do planeta de segundo em segundo ate o estoque, e os 16 voltavam pra zona depois de cada limpeza do
			// palco -- nas duas rodadas de 2026-11-17 sem esta linha, 17 corpos sairam antes da terceira cena (os 16 e o vizinho).
			_faunaDeAntes = Jandirus.Core.Npc.Animais.Ligado;
			Jandirus.Core.Npc.Animais.Ligado = false;

			OQueOOlhoVaiJulgar();

			_preparadoEm = Time.GetTicksMsec();
			_espera = 0;   // daqui ate o mundo acabar de nascer, a pergunta e por quadro
			return;
		}

		// ============================ (2026-11-17, o pedido 237) O MUNDO ACABOU DE NASCER ============================
		// O servidor desta bancada povoa o mundo na partida, um cidadao por tique (uns 16 s pros 468 do plano), e limpar o palco
		// antes de a fila acabar deixa pra tras quem ainda vai nascer na zona. Limpo aos 3 s (a primeira versao), ficavam os 6 ou 7
		// ultimos cidadaos da Terra. Limpo depois de 1 s sem corpo novo na zona (a segunda: uns 8 s em Vegeta), ficavam o Rei e o
		// Principe Vegeta, que sao dos ultimos do plano inteiro (uns 12 s): nasceram com o palco ja limpo, acharam so o robo e o
		// atacaram no meio da cena do `ssj1` (a rodada c16: 17 e 12 pedidos de quadrado marrom, a cratera aos 23,5 s). A primeira
		// limpeza espera a fila do povoamento ESVAZIAR; com a fauna desligada, depois dela nao nasce mais ninguem na zona, e o
		// `EsvaziarOPalco` de cada cena seguinte confere isso.
		// ==========================================================================================================
		if (Jandirus.Server.GameServer.Instance is { Running: true } servidor)
		{
			// (com prazo: uma fila que nao esvazia nao pode deixar a bancada parada, sem veredito)
			bool noPrazo = Time.GetTicksMsec() - _preparadoEm < PrazoDoMundoMs;
			if (servidor.PorNascerNoPovoamentoDeTeste > 0 && noPrazo) return;
			// REGUA DE GUARDA, lida de novo na hora em que a espera acaba: com a espera ela so reprova se a fila estourar o prazo
			// -- e, sem a espera, sempre (aos 3 s ha centenas na fila). Quem mede o EFEITO e o "NINGUEM VOLTOU" das limpezas seguintes.
			int porNascer = servidor.PorNascerNoPovoamentoDeTeste;
			Conferir(porNascer == 0, $"o mundo acabou de nascer antes da primeira limpeza do palco ({porNascer} cidadao(s) na fila do povoamento)");
		}

		EsvaziarOPalco(Roteiro[0]);

		Nota($"  --     zoom={World.Instancia?.ZoomDeTeste}  janela={GetViewport().GetVisibleRect().Size}");
		Nota($"  --     PoeiraDeEstrago.PedidosDeTeste na largada = {PoeiraDeEstrago.PedidosDeTeste}");

		_estado = 1;
		_espera = 1.5;
	}

	/// <summary>
	/// O ENUNCIADO, ESCRITO ANTES DE QUALQUER FOTO SAIR.
	///
	/// Nao e checagem: foto nao tem legenda, e escrever a expectativa depois do resultado deixa
	/// qualquer imagem ser lida como confirmacao do que quer que ela mostre. Foi assim que a poeira
	/// de cinematica foi lida como rampa de cor por duas rodadas (`RoboDeColada.OQueOOlhoVaiJulgar`).
	/// </summary>
	private static void OQueOOlhoVaiJulgar()
	{
		Nota("  --     1. CRATERA: nas fotos de ANTES do instante de troca o chao tem que estar");
		Nota("  --        INTEIRO -- sem buraco, sem nuvem. O buraco aparece na foto do instante da");
		Nota("  --        troca e nao antes. Cratera no meio = o pedido 1 do dono continua de pe.");
		Nota("  --     2. RAIOS (so no `ssj1`): risco branco caindo do ceu, LONGE do boneco, em");
		Nota("  --        fotos do comeco, do meio E do fim. Se so houver no fim, virou pulso.");
		Nota("  --     3. PEDRAS: pedaco de rocha subindo, ESPALHADO pela tela inteira e presente em");
		Nota("  --        TODAS as fotos, inclusive na primeira. Poucas e coladas no boneco = o");
		Nota("  --        pedido 3c continua de pe.");
		Nota("  --     4. QUADRADO MARROM: NAO pode haver nenhum. Ele e escombro quadrado caindo com");
		Nota("  --        fumacinha, como se uma parede tivesse quebrado. Este e o unico pedido que e");
		Nota("  --        uma AUSENCIA -- procure por ele de proposito.");
		Nota("");
	}

	// =====================================================================
	// O PALCO SEM POVO
	// =====================================================================
	/// <summary>
	/// (2026-11-17, o pedido 237) NINGUEM MAIS NA ZONA E O CHAO LIMPO, antes de cada cena.
	///
	/// ============================ A CENA ERA REPROVADA PELA BRIGA DO VIZINHO ============================
	/// O que esta bancada conta e o que esta PLANTADO -- a cratera e a nuvem nos filhos do `Decalques`, o quadrado marrom no
	/// `PoeiraDeEstrago.PedidosDeTeste` --, e o mundo inteiro planta nesses dois lugares: um par de habitantes em `Sparring` perto
	/// do berco abre cratera, levanta poeira e pede o quadrado marrom na tela de quem esta por perto. Medido nas 12 rodadas de
	/// 2026-11-16/17 com `--diagia`: as 5 com um par treinando reprovaram de 4 a 9 reguas ("ZERO quadrado marrom", "nao apareceu
	/// ANTES da troca", "nenhuma nuvem de poeira antes da cratera", "a folha da cratera e a pequena"), e as 7 sem ele, nenhuma delas.
	///
	/// A limpeza do povo e a do servidor (`PalcoC_SemPovo`: a zona inteira) e ela e CONFERIDA: um corpo de bancada posto a
	/// <see cref="TilesDoVizinho"/> tiles -- fora da tela, dentro do palco -- tem que ter saido do mundo quando ela volta. Sem a
	/// limpeza ele fica e a regua daqui reprova: e o contra-exemplo, e ele nao depende de haver vizinho treinando na rodada. A do
	/// chao (`Decalques.Limpar`) e conferida no `Comecar`: a cratera da cena anterior e o contra-exemplo dela.
	///
	/// E OS TIROS DE QUEM SAIU SAEM JUNTO (`PalcoC_SemPovo`): um tiro sem dono nao fere, mas estoura no fim do voo e planta cratera e
	/// quadrado marrom no meio da cena seguinte -- visto na rodada c16, na cena do `legendary`. O vizinho sai com uma esfera na mao
	/// (`PalcoC_VizinhoAtira`), e a regua daqui conta os tiros que ficaram sem dono na zona: sem a limpeza dos tiros, fica a dele.
	///
	/// ANTES DA ESPERA, e nao colada na cena: o que ja vinha pela rede quando o povo saiu (um estouro, uma marca) tem os segundos da
	/// espera pra chegar, e ai e o "chao INTEIRO quando a cena comeca" que diz que o palco nao estava limpo.
	/// ====================================================================================================
	/// </summary>
	private void EsvaziarOPalco(string id)
	{
		Decalques.Instancia?.Limpar();

		if (Jandirus.Server.GameServer.Instance is not { Running: true } srv || C is not { } cli)
		{
			Conferir(false, $"`{id}`: o palco fica SEM POVO antes da cena (nao ha servidor neste processo: suba com `--host`)");
			return;
		}

		int vizinho = srv.PalcoC_Vizinho(cli.LocalId, TilesDoVizinho);
		bool comEsfera = srv.PalcoC_VizinhoAtira(vizinho);
		int sairam = srv.PalcoC_SemPovo(cli.LocalId);
		Conferir(vizinho != 0 && !srv.PalcoC_NoMundo(vizinho),
				 $"`{id}`: o palco fica SEM POVO antes da cena -- o corpo de bancada posto a {TilesDoVizinho} tiles saiu do mundo "
			   + $"com a limpeza ({sairam} corpo(s) sem cliente sairam da zona)");
		int semDono = srv.PalcoC_TirosSemDono(cli.LocalId);
		Conferir(comEsfera && semDono == 0,
				 $"`{id}`: ...e os TIROS de quem saiu saem junto -- a esfera que o vizinho de bancada segurava nao ficou no ar "
			   + $"(a esfera nasceu: {(comEsfera ? "sim" : "NAO")}; {semDono} tiro(s) sem dono na zona)");

		// DA SEGUNDA LIMPEZA EM DIANTE NAO HA MAIS QUEM TIRAR: o mundo ja tinha nascido inteiro na primeira e a fauna esta
		// desligada (ver `Preparar`). Quem sai e so o vizinho que esta propria limpeza pos.
		if (_limpezas++ > 0)
			Conferir(sairam == 1,
					 $"`{id}`: e NINGUEM VOLTOU pra zona desde a limpeza anterior -- so o vizinho de bancada saiu agora ({sairam} corpo(s))");
	}

	/// <summary>Quantas vezes o palco ja foi limpo nesta rodada.</summary>
	private int _limpezas;

	/// <summary>O <see cref="Preparar"/> ja fez a parte de uma vez so, e como a chave da fauna estava antes de ele a desligar.</summary>
	private bool _preparado, _faunaDeAntes;

	/// <summary>Quando (relogio do processo, ms) o <see cref="Preparar"/> comecou a esperar o mundo nascer, e ate quanto ele espera.</summary>
	private ulong _preparadoEm;
	private const ulong PrazoDoMundoMs = 60_000;

	/// <summary>A fauna volta a ser o que era: no veredito e, se a janela fechar antes dele, na saida da arvore.</summary>
	private void DevolverAFauna() { if (_preparado) Jandirus.Core.Npc.Animais.Ligado = _faunaDeAntes; }

	public override void _ExitTree() => DevolverAFauna();

	/// <summary>
	/// A que distancia do robo o vizinho de bancada e posto, em tiles: fora da tela (o plano aberto mostra 10 pra cada lado) e ALEM
	/// dos 30 tiles da limpeza de perto do `--diaglimite` (`PalcoL_SemPovo`) -- uma limpeza que so tirasse quem esta perto deixaria o
	/// vizinho no mundo, e a regua do palco sem povo reprova: o que esta bancada precisa e a zona INTEIRA vazia.
	/// </summary>
	private const int TilesDoVizinho = 40;

	// =====================================================================
	// 2. COMECAR UMA CENA -- pelo caminho do jogo
	// =====================================================================
	/// <summary>
	/// `World.AoMudarForma` com <see cref="Jandirus.Core.Forms.DegrauDeCena.Estreia"/> e o MESMO
	/// caminho por onde o pacote do servidor entra -- e nao uma chamada a `Transformacao.Rodar` na
	/// mao. E a mesma escolha do `RoboDeForma.AIdaEAVolta` e pelo mesmo motivo: uma cena montada a
	/// mao prova que o tocador toca, nao que o jogo a toca.
	///
	/// PASSA PELA BASE ANTES, sempre: sem isso a segunda e a terceira cena receberiam `de == para`
	/// (o corpo ficou na forma anterior) e o `AoMudarForma` poderia tratar como "nada mudou".
	/// </summary>
	private void Comecar()
	{
		if (Mundo is not { } mundo || Corpo is not { } corpo) return;
		int eu = C?.LocalId ?? 0;
		if (eu == 0) { Conferir(false, "a bancada esta conectada"); return; }

		if (_filmar) { FilmarEnrage(); return; }
		if (Array.IndexOf(OS.GetCmdlineArgs(), "--pose473") >= 0)
		{
			_acabou = true;
			ProvarEnrage(mundo, corpo, eu);
			return;
		}

		string id = Roteiro[_cenaAtual];
		if (Jandirus.Core.Forms.Catalogo.Def(id) is not { } def
			|| Jandirus.Core.Forms.Cinematicas.Para(def) is not { } roteiro)
		{
			Conferir(false, $"a forma `{id}` tem cena");
			_estado = 3;
			return;
		}

		// (2026-11-17, o pedido 237) O CHAO DE ANTES: o que ja esta plantado quando a cena nasce nao e dela. Ver `EsvaziarOPalco`.
		(int craterasDeAntes, _, int nuvensDeAntes) = ContarDecalques();
		Conferir(craterasDeAntes == 0 && nuvensDeAntes == 0,
				 $"`{id}`: o chao esta INTEIRO quando a cena comeca ({craterasDeAntes} cratera(s) e {nuvensDeAntes} nuvem(ns) de poeira "
			   + "no mundo)");

		ushort b = Jandirus.Core.Forms.Catalogo.Rede(Jandirus.Core.Forms.Catalogo.IdBase);
		mundo.AoMudarForma(eu, b, b, Jandirus.Core.Forms.DegrauDeCena.Nenhuma);
		mundo.AoMudarForma(eu, b, def.IdRede, Jandirus.Core.Forms.DegrauDeCena.Estreia);

		// A CENA E ACHADA NA ARVORE e nao guardada de quem a criou: quem a cria e o `World`, la dentro.
		_cena = null;
		foreach (Node n in corpo.GetParent().GetChildren()) if (n is Transformacao tr) _cena = tr;
		if (_cena is null) { Conferir(false, $"`{id}`: nasceu cena viva no corpo"); _estado = 3; return; }

		_dur = roteiro.Segundos;

		// ============================ O INSTANTE DA TROCA E LIDO DO ROTEIRO JA FUNILADO ============================
		// `Cinematica.Beats` passa pelo funil no `init`, entao o beat que carrega `Efeito.Cratera` E o
		// que assume a forma -- por construcao, e nao por convencao. Ler daqui e o unico jeito de a
		// agenda das fotos acompanhar sozinha o dia em que um prazo do DM for recontado; um numero
		// cravado aqui fotografaria o instante errado e ninguem saberia.
		// ======================================================================================================
		_assume = _dur;
		foreach (Jandirus.Core.Forms.Beat bt in roteiro.Beats)
			if (bt.Faz.HasFlag(Jandirus.Core.Forms.Efeito.Cratera)) { _assume = bt.Em; break; }

		MontarAgenda();

		_poeiraAntes = PoeiraDeEstrago.PedidosDeTeste;
		_primeiraCratera = _primeiraFumaca = _primeiraPedra = _ultimaPedra = -1;
		_pedrasPico = _craterasPico = _fumacaPico = _particulasPico = 0;
		_pedraPerto = float.MaxValue;
		_pedraLonge = 0;
		_quadros = _quadrosComPedra = 0;
		_crateraGrande = false;
		_raiosVistos = _fotosDeRaio = _quadrosComRaio = 0;
		_fotoDeRaioEm = 0;
		_agendaProx = 0;
		_foto = 0;

		Nota("");
		Nota($"===== `{id}` -- {_dur:0.0}s de cena, a troca aos {_assume:0.0}s, "
		   + $"ceu descarrega={roteiro.OCeuDescarrega}, chao solto={roteiro.OChaoSeSolta}, "
		   + $"cratera {(Jandirus.Core.Forms.Catalogo.NasceDaRaiva(def) ? "GRANDE (raiva)" : "pequena")}");

		_estado = 2;
		_espera = 0;
	}

	/// <summary>
	/// OS INSTANTES FOTOGRAFADOS, e eles sao DERIVADOS da cena e nao uma lista de segundos.
	///
	/// Quatro deles cercam a troca (dois antes, dois depois) porque a pergunta 1 do dono e sobre um
	/// LIMIAR: "antes tinha buraco?" so se responde com uma foto colada no instante anterior. Os
	/// outros varrem a cena pra as perguntas 2 e 3, que sao sobre DURACAO -- comeco, um terco, dois
	/// tercos, e o ultimo suspiro.
	/// </summary>
	private void MontarAgenda()
	{
		_agenda.Clear();
		double[] pedidos =
		[
			0.35,
			_assume * 0.20, _assume * 0.45, _assume * 0.70,
			_assume - 0.45, _assume - 0.15,
			_assume + 0.20, _assume + 1.10,
			_dur - 0.20,
		];
		foreach (double p in pedidos)
			if (p > 0 && p < _dur && !_agenda.Exists(x => Mathf.Abs(x - p) < 0.12)) _agenda.Add(p);
		_agenda.Sort();
	}

	// =====================================================================
	// 3. AMOSTRAR -- todo quadro, e sem perguntar nada ao roteiro
	// =====================================================================
	/// <summary>
	/// ============================ O QUE ESTA PLANTADO, E NAO O QUE FOI PEDIDO ============================
	/// A cratera, a fumaca e os quadrados marrons sao contados na ARVORE (os filhos vivos do
	/// <see cref="Decalques"/>) e nao num contador de chamadas. A diferenca importa: um decalque
	/// pedido cujo `.tres` nao carregou some do `Plantar` num `return` calado, e o contador de
	/// pedidos diria "caiu a cratera" com o chao intacto na foto.
	///
	/// O TIPO SE RECUPERA PELA ARTE, que e a unica marca que o node carrega: `big crater.tres` e a
	/// grande (a de raiva), `Craters.tres` e a pequena, e a fumaca e a UNICA textura solta plantada
	/// pelo `Decalques` (`dust cloud 2018.png`). Ver `Decalques.Arte`.
	/// ================================================================================================
	/// </summary>
	private void Amostrar()
	{
		if (_cena is null || !IsInstanceValid(_cena)) return;
		double t = _cena.TempoDeTeste;
		_quadros++;

		(int crateras, int grandes, int fumaca) = ContarDecalques();
		if (crateras > 0 && _primeiraCratera < 0) _primeiraCratera = t;
		if (fumaca > 0 && _primeiraFumaca < 0) _primeiraFumaca = t;
		if (grandes > 0) _crateraGrande = true;
		_craterasPico = Math.Max(_craterasPico, crateras);
		_fumacaPico = Math.Max(_fumacaPico, fumaca);

		int pedras = _cena.PedrasVivasDeTeste;
		_pedrasPico = Math.Max(_pedrasPico, pedras);
		if (pedras > 0)
		{
			_quadrosComPedra++;
			if (_primeiraPedra < 0) _primeiraPedra = t;
			_ultimaPedra = t;
			if (Corpo is { } corpo)
				foreach (Vector2 p in _cena.PedrasDeTeste)
				{
					float d = p.DistanceTo(corpo.GlobalPosition);
					_pedraPerto = Mathf.Min(_pedraPerto, d);
					_pedraLonge = Mathf.Max(_pedraLonge, d);
				}
		}

		_particulasPico = Math.Max(_particulasPico, ContarParticulas(_cena));

		// ============================ A FOTO QUE PERSEGUE O RAIO ============================
		// A agenda de instantes NAO consegue fotografar uma descarga, e a conta diz por que: sao 17
		// numa cena de 27,4 s e cada risco fica na tela 0,333 s (`ClimaNaTela`), ou seja o ceu tem
		// raio em ~20% do tempo. Nove fotos agendadas pegariam uma ou duas por SORTE -- e a rodada
		// em que nao pegassem nenhuma nao distinguiria "o raio e raro" de "o raio nao desenha", que
		// e exatamente o cego que a rajada do `--diagforma` ja pagou uma vez.
		//
		// UM QUADRO DE ATRASO, e ele e obrigatorio: `GetTexture().GetImage()` devolve o quadro JA
		// DESENHADO, ou seja o ANTERIOR a este `_Process`. Fotografar no mesmo quadro em que o
		// contador sobe salvaria o ceu limpo de um instante antes do risco existir -- e a foto sairia
		// perfeita, provando o contrario do que se quer.
		// ==================================================================================
		// ============================ O RISCO FOI DESENHADO, OU SO O CEU ACENDEU? ============================
		// `RaiosDaEstreiaDeTeste` conta o PEDIDO. O `ClimaNaTela.Estourar` responde a esse pedido por
		// DOIS canais independentes: o clarao (que nao depende de enquadramento) e o risco em
		// zigue-zague (que so sai se o ponto passar no teste `naTela`). Uma tempestade que so
		// acendesse o ceu contaria 17 e nao teria um raio na tela -- e o log inteiro sairia verde.
		//
		// Entao o node do risco e lido da ARVORE, pelo nome, todo quadro. E o mesmo principio do resto
		// desta bancada (a cratera tambem e contada na arvore e nao no contador de plantios).
		if (Raio() is { } risco && risco.Visible) _quadrosComRaio++;

		if (_fotoDeRaioEm > 0 && t >= _fotoDeRaioEm)
		{
			_fotoDeRaioEm = 0;
			string onde = Raio() is { } n
				? $"quad em tela {n.GetGlobalTransformWithCanvas().Origin}, "
				+ $"{n.Scale * (World.Instancia?.ZoomDeTeste ?? 1)} px, visivel={n.Visible}"
				: "sem node de raio na arvore";
			Nota($"  --     t={t:00.0}s  RAIO #{_raiosVistos}: {onde}");
			Salvar(NomeDeRaio(t));
		}
		if (_cena.RaiosDaEstreiaDeTeste > _raiosVistos)
		{
			_raiosVistos = _cena.RaiosDaEstreiaDeTeste;
			// UMA A CADA CINCO, E NAO AS QUATRO PRIMEIRAS. As quatro primeiras cairiam todas nos seis
			// segundos iniciais, e a pergunta do dono e sobre "durante TODA a cinematica" -- quatro
			// fotos do comeco responderiam "comecou", que ja se sabia. Com 17 descargas na cena, uma
			// a cada cinco da comeco, meio, dois tercos e fim.
			if (_raiosVistos % 5 == 1 && _fotosDeRaio < 4) _fotoDeRaioEm = t + AtrasoDaFotoDeRaio;
		}
	}

	/// <summary>
	/// O NODE DO RISCO, achado pelo nome na arvore. Nulo enquanto o clima nao subiu.
	///
	/// Ele e filho do proprio <see cref="ClimaNaTela"/> e nao da camada de tela -- e a propriedade
	/// `RaioNoMundo` de la existe justamente pra trancar isso -- entao procura-lo pela raiz acha o
	/// node certo e um so.
	/// </summary>
	private Sprite2D? Raio() => GetTree().Root.FindChild("Raio", true, false) as Sprite2D;

	/// <summary>
	/// QUANTO A FOTO ESPERA DEPOIS DE A DESCARGA SER PEDIDA, em segundos de cena.
	///
	/// ============================ UM QUADRO DE ATRASO NAO BASTA, E A PRIMEIRA RODADA PROVOU ============================
	/// Eu fotografava no quadro seguinte ao contador subir, pelo argumento (correto) de que
	/// `GetImage` devolve o quadro JA DESENHADO. Quatro fotos sairam, as quatro com `visivel=True` e
	/// o quad bem posto na tela -- e ZERO pixel de raio dentro do proprio retangulo dele (medido:
	/// nenhum pixel com azul acima do vermelho na regiao inteira do quad). Eu quase reportei "a
	/// tempestade conta 17 e nao desenha nada".
	///
	/// O RISCO DESCE. `Raio.gdshader` tem `frente = idade/0.25` e descarta todo pixel abaixo dela:
	/// aos 0 % de vida o raio nao existe, e ele so termina de descer a 25 % da vida. Como a vida
	/// inteira e 0,333 s (`ClimaNaTela.Raio(delta)`, `idade` a 3,0/s) e o jogo roda a ~116 fps, dois
	/// quadros sao 2 % da vida -- eu estava fotografando o raio antes de ele ter descido.
	///
	/// 0,10 s = 30 % da vida: o risco ja desceu inteiro e o `brilho` ainda esta cheio (ele so comeca
	/// a cair a 55 %). E o unico ponto da vida em que a foto responde a pergunta do dono.
	/// ==============================================================================================================
	/// </summary>
	private const double AtrasoDaFotoDeRaio = 0.10;

	/// <inheritdoc cref="Amostrar"/>
	private int _raiosVistos, _fotosDeRaio, _quadrosComRaio;

	/// <summary>Tempo de cena em que a foto do raio sai. Zero = nao ha foto pendente.</summary>
	private double _fotoDeRaioEm;

	private string NomeDeRaio(double t) =>
		$"user://cena-{_cenaAtual + 1}-{Roteiro[_cenaAtual]}-RAIO{++_fotosDeRaio}-t{t:00.0}.png";

	/// <summary>Crateras (pequenas+grandes), so as grandes, e nuvens de poeira vivas na arvore.</summary>
	private static (int Crateras, int Grandes, int Fumaca) ContarDecalques()
	{
		if (Decalques.Instancia is not { } d) return (0, 0, 0);
		int cr = 0, gr = 0, fu = 0;
		foreach (Node n in d.GetChildren())
		{
			switch (n)
			{
				case AnimatedSprite2D a when a.SpriteFrames is { } f:
					string arte = f.ResourcePath;
					// `craterseries.tres` E O SULCO DO SOCO e nao a cratera -- ver `Decalques.Arte`.
					// Contar por "contem crater" pegaria o rastro de combate junto e a medida ficaria
					// alta por um motivo que nao e este.
					if (arte.EndsWith("big crater.tres", StringComparison.OrdinalIgnoreCase)) { cr++; gr++; }
					else if (arte.EndsWith("Craters.tres", StringComparison.OrdinalIgnoreCase)) cr++;
					break;
				case Sprite2D s when s.Texture is { } tex
								  && tex.ResourcePath.Contains("dust cloud", StringComparison.OrdinalIgnoreCase):
					fu++;
					break;
			}
		}
		return (cr, gr, fu);
	}

	/// <summary>
	/// EMISSOR DE PARTICULA VIVO NA ARVORE DA CINEMATICA -- deste node pra baixo, e so dele.
	///
	/// O dono ja rejeitou particula pra as pedras uma vez -- *"nas cinematicas e pra tirar o efeito
	/// de pedras levitando em particulas, ficou mt feio, prefiro usar o proprio rising rocks .png"* --
	/// e o quadrado marrom (`PoeiraDeEstrago`) tambem e emissor. Contar aqui e o que separa "o bit
	/// foi aposentado" de "nada mais emite": aposentar o bit fecha o caminho ANTIGO, este contador
	/// fecha o caminho NOVO, que e literalmente como o efeito entrou da primeira vez.
	///
	/// ============================ O ESCOPO E A CENA, E A PRIMEIRA RODADA E QUEM DIZ POR QUE ============================
	/// Isto estava varrendo `GetTree().Root` -- a arvore INTEIRA -- e reprovou as tres cenas com
	/// "2 emissores" enquanto o efeito estava perfeito. Os dois sao do jogo e nao da cinematica: o
	/// `ClimaNaTela._queda` (a neblina que esta propria bancada acabou de pedir no preparo, ou seja
	/// eu reprovava a minha propria linha) e o `RaiosDaForma._fogo`, a faisca que anda no corpo
	/// transformado -- que e um sistema separado e que o dono nunca pediu pra tirar.
	///
	/// A varredura certa e a do `RoboDeForma:10494`, e ela ja estava escrita: da cena pra baixo,
	/// recursiva. Pega o emissor exista onde existir DENTRO do tocador -- junto da aura grande, dos
	/// feixes, na raiz --, sem confundir o efeito da cena com o cenario em volta dela.
	/// ==============================================================================================================
	/// </summary>
	private static int ContarParticulas(Node raiz)
	{
		int n = raiz is GpuParticles2D ? 1 : 0;
		foreach (Node f in raiz.GetChildren()) n += ContarParticulas(f);
		return n;
	}

	// =====================================================================
	// 4. A FOTO, e o fim da cena
	// =====================================================================
	private void Fotografar()
	{
		if (_cena is null || !IsInstanceValid(_cena)) { Fechar_(); return; }
		double t = _cena.TempoDeTeste;

		if (_agendaProx < _agenda.Count && t >= _agenda[_agendaProx])
		{
			_agendaProx++;
			(int cr, int gr, int fu) = ContarDecalques();
			string nome = $"user://cena-{_cenaAtual + 1}-{Roteiro[_cenaAtual]}-{++_foto:00}-t{t:00.0}.png";
			Salvar(nome);
			Nota($"  --     t={t:00.0}s  pedras={_cena.PedrasVivasDeTeste,2}  cratera={cr}{(gr > 0 ? " (GRANDE)" : "")}"
			   + $"  poeira={fu,2}  raios={_cena.RaiosDaEstreiaDeTeste,2}"
			   + $"  quadradoMarrom={PoeiraDeEstrago.PedidosDeTeste - _poeiraAntes}"
			   + $"  -> {nome.GetFile()}");
		}

		if (t >= _dur) Fechar_();
	}

	private void Salvar(string destino)
	{
		try
		{
			Image? img = GetViewport()?.GetTexture()?.GetImage();
			if (img == null || img.IsEmpty()) { Nota("  --     sem foto (headless nao renderiza)"); return; }
			img.SavePng(ProjectSettings.GlobalizePath(destino));
		}
		catch (Exception e) { Nota("  --     sem foto: " + e.Message); }
	}

	/// <summary>O veredito desta cena, dito em numero -- e depois a proxima.</summary>
	private void Fechar_()
	{
		string id = Roteiro[_cenaAtual];
		int quadrosMarrons = PoeiraDeEstrago.PedidosDeTeste - _poeiraAntes;

		Nota($"  --     RESUMO `{id}`: pedras pico={_pedrasPico} (alvo={_cena?.AlvoDePedrasDeTeste}), "
		   + $"tiles={_cena?.TilesDePedraDeTeste}, alcance={_cena?.AlcanceDePedraDeTeste} tiles, "
		   + $"distancia {_pedraPerto:0}..{_pedraLonge:0} px");

		// ---- 4 (a AUSENCIA) ----
		Conferir(quadrosMarrons == 0,
				 $"`{id}`: ZERO quadrado marrom -- nenhum pedido a `PoeiraDeEstrago` na cena inteira "
			   + $"({quadrosMarrons})");

		// ---- 1 (a cratera) ----
		// O LIMIAR E O INSTANTE DA TROCA COM MEIO SEGUNDO DE FOLGA, e a folga e do QUADRO e nao do
		// gosto: a amostragem roda uma vez por quadro, e o beat pode vencer entre duas amostras.
		Conferir(_primeiraCratera >= 0,
				 $"`{id}`: a cratera APARECEU na tela (t={_primeiraCratera:0.0}s)");
		Conferir(_primeiraCratera >= _assume - 0.5,
				 $"`{id}`: e ela nao apareceu ANTES da troca -- surgiu aos {_primeiraCratera:0.0}s, "
			   + $"a troca e aos {_assume:0.0}s");
		Conferir(_primeiraFumaca < 0 || _primeiraFumaca >= _assume - 0.5,
				 $"`{id}`: nenhuma nuvem de poeira antes da cratera (primeira aos {_primeiraFumaca:0.0}s)");

		bool deveSerGrande = Jandirus.Core.Forms.Catalogo.Def(id) is { } d
						  && Jandirus.Core.Forms.Catalogo.NasceDaRaiva(d);
		Conferir(_crateraGrande == deveSerGrande,
				 $"`{id}`: a folha da cratera e a {(deveSerGrande ? "GRANDE" : "pequena")} "
			   + $"({(_crateraGrande ? "big crater.tres" : "Craters.tres")})");

		// ---- 3 (as pedras) ----
		// "DO INICIO AO FIM" MEDIDO COMO COBERTURA e nao como "apareceu": uma leva unica no comeco
		// tambem daria `_primeiraPedra` baixo. O que responde o pedido do dono e a fracao de quadros
		// da cena inteira em que havia pedra na tela.
		double cobertura = _quadros == 0 ? 0 : 100.0 * _quadrosComPedra / _quadros;
		Conferir(cobertura > 95,
				 $"`{id}`: havia pedra na tela em {cobertura:0}% dos quadros da cena "
			   + $"({_primeiraPedra:0.0}s ate {_ultimaPedra:0.0}s de {_dur:0.0}s)");

		// ---- 2 (os raios) ----
		int raios = _cena?.RaiosDaEstreiaDeTeste ?? 0;
		bool deveDescarregar = Jandirus.Core.Forms.Catalogo.Def(id) is { } dd
							&& Jandirus.Core.Forms.Cinematicas.Para(dd) is { } cn && cn.OCeuDescarrega;
		Conferir(deveDescarregar ? raios > 0 : raios == 0,
				 $"`{id}`: {raios} descarga(s) do ceu -- {(deveDescarregar ? "esta cena e a estreia do SSJ1" : "esta cena nao e a estreia do SSJ1")}");

		// ============================ E A METADE QUE O CONTADOR NAO RESPONDE ============================
		// Cada risco fica na tela 0,333 s (`ClimaNaTela.Raio(delta)`, `idade` a 3,0/s). Numa cena de
		// 27,4 s com 17 descargas isso e ~5,7 s de risco, ou seja ~20% dos quadros. O piso e posto BEM
		// abaixo (5%) de proposito: ele nao existe pra medir a cadencia -- quem faz isso e o contador
		// de cima --, existe pra separar "o ceu acendeu" de "o ceu acendeu E o risco foi desenhado",
		// que sao dois canais independentes dentro do `Estourar` e so um deles se ve.
		// ==========================================================================================
		double comRisco = _quadros == 0 ? 0 : 100.0 * _quadrosComRaio / _quadros;
		if (deveDescarregar)
			Conferir(comRisco > 5,
					 $"`{id}`: o RISCO foi desenhado em {comRisco:0}% dos quadros -- nao so o clarao do ceu "
				   + $"({_quadrosComRaio} de {_quadros})");

		Conferir(_particulasPico == 0,
				 $"`{id}`: nenhum emissor de particula vivo em cena ({_particulasPico})");

		// --- proxima ---
		_cenaAtual++;
		_estado = 3;
		_espera = 1.0;
	}

	/// <summary>Volta pra base e engata a proxima -- ou fecha o log.</summary>
	private void Entre()
	{
		if (Mundo is { } mundo && C is { } c && _cenaAtual > 0)
		{
			ushort b = Jandirus.Core.Forms.Catalogo.Rede(Jandirus.Core.Forms.Catalogo.IdBase);
			mundo.AoMudarForma(c.LocalId, Jandirus.Core.Forms.Catalogo.Rede(Roteiro[_cenaAtual - 1]), b,
							   Jandirus.Core.Forms.DegrauDeCena.Nenhuma);
		}

		if (_cenaAtual < Roteiro.Length)
		{
			// TRES SEGUNDOS ENTRE CENAS, e eles nao sao respiro: a cratera pequena vive 18 s e a
			// grande 40 (`Decalques.Prazo`). Emendar direto faria a cratera da cena ANTERIOR estar
			// viva na arvore quando a proxima comeca, e o `_primeiraCratera` da proxima marcaria
			// zero -- ou seja a checagem de "nao apareceu antes da troca" reprovaria por heranca.
			// Tres segundos nao apagam a cratera velha; quem a apaga e o `EsvaziarOPalco`, na linha abaixo.
			EsvaziarOPalco(Roteiro[_cenaAtual]);
			_espera = 3.0;
			_estado = 1;
			return;
		}

		// (2026-11-17, o pedido 237) DEPOIS DAS TRES CENAS, AS PEDRAS PERTO DE PAREDE: duas cenas com o relogio na mao, uma por passo
		// -- a volta pra base de cada uma e a do comeco deste metodo, na chamada seguinte.
		if (_passoDasPedras < 2)
		{
			AsPedrasPertoDeParede(comODefeito: _passoDasPedras == 1);
			_passoDasPedras++;
			_espera = 1.0;
			return;
		}

		_acabou = true;
		DevolverAFauna();
		Nota("");
		Nota("===== BANCADA DE OLHAR A CINEMATICA =====");
		GD.Print(_falhas.Count == 0
			? "[cena] ===== TUDO OK ====="
			: $"[cena] ===== {_falhas.Count} FALHA(S) =====\n[cena]   " + string.Join("\n[cena]   ", _falhas));
		Nota("as fotos estao em " + ProjectSettings.GlobalizePath("user://"));
	}

	// =====================================================================
	// 5. AS PEDRAS PERTO DE PAREDE -- duas cenas com o relogio na mao
	// =====================================================================
	/// <summary>
	/// (2026-11-17, o pedido 237) COM METADE DO CHAO DE PAREDE, A CENA SOLTA UMA PEDRA POR VAGA DA CADENCIA -- e o defeito injetado, nao.
	///
	/// ============================ A PEDRA SORTEADA NA PAREDE PERDIA A VEZ ============================
	/// O `Transformacao.NascerPedra` sorteia um tile, e quando ele era parede devolvia falso: a vez daquela pedra estava gasta e a
	/// proxima so vinha um intervalo depois. Num berco de beira de agua e de cidade o chao enchia mais devagar do que a cadencia
	/// promete, e duas paredes seguidas no comeco deixavam a cena sem pedra nenhuma -- a regua "havia pedra na tela em mais de 95%
	/// dos quadros" reprovou o `ssg` (92%: a primeira pedra aos 1,5 s de 17,2) e o `ssj1` em 3 das 7 rodadas de 2026-11-16/17
	/// nascidas na Terra, e em nenhuma das 11 nascidas em Vegeta. E o pedido 3 do dono: pedra "em TODAS as fotos, inclusive na
	/// primeira".
	///
	/// O berco e sorteado, entao a regua daqui poe a parede ela mesma: `Transformacao.MetadeDoChaoEParedeDeTeste` faz de parede os
	/// tiles de soma par, em qualquer chao. A cena e a ENCURTADA da ultima forma do roteiro (a mesma conta de cadencia, sem cutscene
	/// e sem musica), com o relogio na mao: bombeada ate o meio da ultima vaga medida, antes de qualquer pedra morrer, as nascidas
	/// sao as vivas. Com o defeito, cada vaga nasce com meia chance: as <see cref="VagasDePedra"/> todas, uma vez em 4 mil.
	/// ====================================================================================================
	/// </summary>
	private void AsPedrasPertoDeParede(bool comODefeito)
	{
		if (!comODefeito)
		{
			Nota("");
			Nota($"===== AS PEDRAS PERTO DE PAREDE (a encurtada do `{Roteiro[^1]}`, metade do chao de parede, o relogio na mao) =====");
		}

		(int nascidas, int vagas, string porque) = PedrasNascidasComMetadeDoChaoDeParede(comODefeito);
		if (porque.Length > 0)
		{
			Conferir(false, $"deu pra medir as pedras perto de parede ({porque})");
			return;
		}

		if (comODefeito)
			Conferir(nascidas < vagas,
					 "(defeito injetado: a parede sorteada gasta a vez da pedra) a mesma regua REPROVA "
				   + $"({nascidas} nascida(s) em {vagas} vaga(s))");
		else
			Conferir(nascidas == vagas,
					 "com metade do chao de parede, a cena solta UMA PEDRA POR VAGA da cadencia "
				   + $"({nascidas} nascida(s) em {vagas} vaga(s))");
	}

	/// <summary>Quantas vagas da cadencia a regua das pedras mede.</summary>
	private const int VagasDePedra = 12;

	/// <summary>O passo do relogio na mao, em segundos de cena: um quadro de 100 fps.</summary>
	private const double PassoDoRelogioDasPedras = 0.01;

	/// <summary>
	/// Ate quando da pra contar nascida como viva, em segundos antes do fim da cena e da vida mais curta de uma pedra
	/// (`Transformacao.VidaMinima`, que o `NascerPedra` ainda arredonda pra baixo em ciclos da folha, de 1,2 s): a pedra que nao tem
	/// um ciclo pela frente nao nasce, e a que viveu a vida minima ja morreu.
	/// </summary>
	private const double FolgaDeUmCicloDaPedra = 1.5;

	/// <summary>Em qual das duas cenas das pedras o roteiro esta. Ver <see cref="Entre"/>.</summary>
	private int _passoDasPedras;

	/// <summary>
	/// Roda a encurtada com metade do chao de parede e o relogio na mao, e devolve quantas pedras nasceram em quantas vagas -- ou por
	/// que nao deu pra medir. A cena sai pelo caminho da interrompida (`QueueFree`).
	/// </summary>
	private (int Nascidas, int Vagas, string Porque) PedrasNascidasComMetadeDoChaoDeParede(bool paredeGastaAVez)
	{
		if (Mundo is not { } mundo || Corpo is not { } corpo || C is not { } cli) return (0, 0, "a bancada nao esta no mundo");
		string id = Roteiro[^1];
		if (Jandirus.Core.Forms.Catalogo.Def(id) is not { } def
			|| Jandirus.Core.Forms.Cinematicas.NoDegrau(def, Jandirus.Core.Forms.DegrauDeCena.Curta) is not { } roteiro)
			return (0, 0, $"a forma `{id}` nao tem cena encurtada");

		Transformacao.MetadeDoChaoEParedeDeTeste = true;
		Transformacao.ParedeGastaAVezDeTeste = paredeGastaAVez;
		try
		{
			ushort b = Jandirus.Core.Forms.Catalogo.Rede(Jandirus.Core.Forms.Catalogo.IdBase);
			mundo.AoMudarForma(cli.LocalId, b, b, Jandirus.Core.Forms.DegrauDeCena.Nenhuma);
			mundo.AoMudarForma(cli.LocalId, b, def.IdRede, Jandirus.Core.Forms.DegrauDeCena.Curta);

			Transformacao? cena = null;
			foreach (Node n in corpo.GetParent().GetChildren()) if (n is Transformacao tr) cena = tr;
			if (cena is null) return (0, 0, $"nao nasceu cena viva no corpo pra encurtada do `{id}`");
			cena.SetProcess(false);

			// A CADENCIA, pela conta do `Transformacao.MontarOChaoSolto`: a janela de enchimento dividida pelo alvo de pedras.
			int alvo = cena.AlvoDePedrasDeTeste;
			double intervalo = Math.Min(Math.Max(roteiro.SegundosPreso, 0.1), Transformacao.EnchimentoMaximo) / Math.Max(1, alvo);
			// O MEIO DA ULTIMA VAGA MEDIDA: longe das duas beiradas do relogio, onde um passo a mais ou a menos mudaria a conta.
			double ate = (VagasDePedra - 0.5) * intervalo;
			if (alvo < VagasDePedra || ate > Math.Min(roteiro.Segundos, Transformacao.VidaMinima) - FolgaDeUmCicloDaPedra)
			{
				cena.QueueFree();
				return (0, 0, $"a encurtada do `{id}` nao comporta {VagasDePedra} vagas antes de a primeira pedra morrer: alvo {alvo}, "
							+ $"uma a cada {intervalo:0.000}s, cena de {roteiro.Segundos:0.0}s");
			}

			int passos = (int)(ate / PassoDoRelogioDasPedras) + 50;
			for (int i = 0; i < passos && cena.TempoDeTeste < ate; i++) cena._Process(PassoDoRelogioDasPedras);
			double chegou = cena.TempoDeTeste;
			int nascidas = cena.PedrasVivasDeTeste;
			cena.QueueFree();
			if (chegou < ate) return (0, 0, $"o relogio da encurtada do `{id}` parou aos {chegou:0.00}s, antes dos {ate:0.00}s da medida");
			return (nascidas, VagasDePedra, "");
		}
		finally
		{
			Transformacao.MetadeDoChaoEParedeDeTeste = false;
			Transformacao.ParedeGastaAVezDeTeste = false;
		}
	}


	// (2026-12-20, o pedido 473) --diagcena com --pose473 testa a mesma pilha usada na filmagem com --filme473.
	private readonly bool _filmar = Array.IndexOf(OS.GetCmdlineArgs(), "--filme473") >= 0;
	private int _trecho473, _fotos473;
	private ulong _ultimo473;
	private bool _viuPose473, _viuVirada473;

	private static CharacterVisual Vestir473(Node2D corpo)
	{
		var v = corpo.GetNode<CharacterVisual>("Visual");
		var cat = Core.Appearance.VisualCatalog.Parse(Godot.FileAccess.GetFileAsString("res://Assets/Data/visual.json"));
		v.Vestir(cat, new Core.Appearance.Appearance
		{
			Cabelo = "Spike",
			Roupa = [new Core.Appearance.PecaDeRoupa("res://Assets/Sprites/Clothes/Clothes_TankTopandPants.tres").Pintar470(0, new(26, 174, 188))]
		}, "Saiyan", "Male");
		v.MostrarRabo(true);
		return v;
	}

	private void Veredito473()
	{
		_acabou = true;
		DevolverAFauna();
		GD.Print(_falhas.Count == 0 ? "[cena] ===== TUDO OK =====" : $"[cena] ===== {_falhas.Count} FALHA(S) =====");
	}

	private void ProvarEnrage(World mundo, Node2D corpo, int eu)
	{
		var vis = Vestir473(corpo);
		var ssj = Catalogo.Def("ssj1")!;
		int donos = vis.DonosDaPoseDeTeste;
		ushort b = Catalogo.Rede(Catalogo.IdBase);
		bool Grito() => vis.PoseDeTeste == "enrage";
		Transformacao Cena(FormaDef d, DegrauDeCena grau)
		{
			var c = Transformacao.Rodar(corpo.GetParent(), corpo, d, Cinematicas.NoDegrau(d, grau)!, souEu: false);
			c.SetProcess(false);
			return c;
		}
		static void Avancar(Transformacao c, double falta)
		{
			double alvo = c.CenaDeTeste.SegundosAteAVirada - falta;
			while (c.Rodando && c.TempoDeTeste + .00001 < alvo) c._Process(Math.Min(.1, alvo - c.TempoDeTeste));
		}
		bool todos = true;
		int formas = 0;
		foreach (var d in Catalogo.Todas)
		{
			bool raiva = Catalogo.NasceDaRaiva(d);
			if (raiva) formas++;
			foreach (var grau in new[]{ DegrauDeCena.Estreia, DegrauDeCena.Curta })
			{
				var cena = Cinematicas.NoDegrau(d, grau);
				if (cena == null) { todos &= !raiva; continue; }
				double t = Transformacao.ViradaDeRaiva(d, cena);
				todos &= raiva ? t > 0 && t == cena.SegundosAteAVirada && t <= cena.SegundosPreso : t == 0;
				if (raiva) Nota($"R473 {d.Id} {grau} virada={t} preso={cena.SegundosPreso}");
			}
		}
		Conferir(todos && formas == 12, "R473.1 catalogo de estreias e repeticoes");
		var cheia = Cena(ssj, DegrauDeCena.Estreia);
		Avancar(cheia, 2.05);
		bool quieto = !Grito();
		Avancar(cheia, 1.99);
		bool roupa = vis.CamadasDeTeste().Any(x => x.Nome == "roupa0" && x.Sprite.Visible && x.Sprite.Animation == "enrage");
		bool pose = Grito() && !vis.CamadasDeTeste().Any(x => x.Nome == "olho" && x.Sprite.Visible);
		Avancar(cheia, .01);
		bool ateFim = Grito();
		Avancar(cheia, -.05);
		Conferir(quieto && pose && roupa && ateFim && !Grito() && vis.DonosDaPoseDeTeste == donos, "R473.2 estreia e traje");
		cheia.Free();
		var curta = Cena(ssj, Cinematicas.Degrau(ssj, false, 49.9));
		Avancar(curta, 2.01);
		quieto = !Grito();
		Avancar(curta, .25);
		pose = Grito();
		Avancar(curta, -.05);
		Conferir(quieto && pose && !Grito(), "R473.3 repeticao curta");
		curta.Free();
		var cortada = Cena(ssj, DegrauDeCena.Curta);
		Avancar(cortada, 1.0);
		pose = Grito();
		cortada.AcabarSeViraDepois(null, 0);
		Conferir(pose && !Grito() && !cortada.Rodando && vis.DonosDaPoseDeTeste == donos, "R473.4 cena interrompida");
		var besta = Catalogo.Def("beast")!;
		var uma = Cena(besta, DegrauDeCena.Curta);
		var outra = Cena(besta, DegrauDeCena.Curta);
		uma.Free();
		pose = Grito();
		outra.Free();
		Conferir(pose && !Grito() && vis.DonosDaPoseDeTeste == donos, "R473.5 duas trancas");
		var normal = Cena(Catalogo.Def("ssj3")!, DegrauDeCena.Curta);
		Avancar(normal, 1);
		Conferir(!Grito(), "R473.6 SSJ3 nao nasce da raiva");
		normal.Free();
		var imediato = Cinematicas.Degrau(ssj, false, 50);
		mundo.AoMudarForma(eu, b, ssj.IdRede, imediato);
		Conferir(imediato == DegrauDeCena.Nenhuma && !Grito() && !vis.PoseTravadaDeTeste, "R473.7 instante sem grito");
		Veredito473();
	}

	private void FilmarEnrage()
	{
		if (Mundo is not { } mundo || Corpo is not { } corpo || C is not { } cli) return;
		ushort b = Catalogo.Rede(Catalogo.IdBase), forma = Catalogo.Rede("ssj1");
		if (_estado == 1)
		{
			_estado = 4;
			_fotos473 = 0;
			_viuPose473 = _viuVirada473 = false;
			Vestir473(corpo);
			mundo.AoMudarForma(cli.LocalId, b, forma, _trecho473 == 0 ? DegrauDeCena.Estreia : DegrauDeCena.Curta);
			_cena = corpo.GetParent().GetChildren().OfType<Transformacao>().LastOrDefault(c => c.Rodando && c.AlvoDaCena == corpo);
			return;
		}
		if (_cena == null || !IsInstanceValid(_cena) || !_cena.Rodando)
		{
			Conferir(_viuPose473 && _viuVirada473 && _foto473[_trecho473] && _fotos473 >= 30, "R473.8 gravacao " + _trecho473);
			mundo.AoMudarForma(cli.LocalId, forma, b, DegrauDeCena.Nenhuma);
			if (++_trecho473 == 2) { Nota("R473.9 dois trechos encerrados"); Veredito473(); return; }
			Decalques.Instancia?.Limpar();
			_estado = 1;
			_t = 0;
			_espera = 2;
			return;
		}
		double relativo = _cena.TempoDeTeste - _cena.CenaDeTeste.SegundosAteAVirada;
		if (relativo < -4.5 || relativo > 2.6) return;
		ulong agora = Time.GetTicksMsec();
		if (agora < _ultimo473 + 16) return;
		_ultimo473 = agora;
		string pose = corpo.GetNode<CharacterVisual>("Visual").PoseDeTeste;
		_viuPose473 |= relativo < 0 && pose == "enrage";
		_viuVirada473 |= relativo >= 0 && pose != "enrage";
		using var quadro = GetViewport().GetTexture().GetImage();
		string arquivo = $"user://grito473-{_trecho473}-{(int)Math.Round(5000 + relativo * 1000):D5}-{agora:D12}.jpg";
		if (quadro.SaveJpg(arquivo, .98f) == Error.Ok) _fotos473++;
		if (pose == "enrage" && relativo > -1.25 && relativo < -1.1 && !_foto473[_trecho473])
			_foto473[_trecho473] = quadro.SavePng($"user://enrage473-{_trecho473}.png") == Error.Ok;
	}

	private readonly bool[] _foto473 = new bool[2];
}
