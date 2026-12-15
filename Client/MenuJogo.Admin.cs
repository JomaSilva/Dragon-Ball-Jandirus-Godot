using Godot;
using Jandirus.Core.Skills;
using Jandirus.Core.Social;
using Jandirus.Net;

namespace Jandirus.Client;

/// <summary>
/// A ABA ADMIN -- os verbs de administracao, mais o que eles nao dao conta de fazer sozinhos:
/// aviso ao servidor, clima, forcar formas, contas, os planetas destruidos, o alvo marcado, e a zona
/// de perigo.
///
/// ============================ CADA SECAO E UM CARTAO, E A ULTIMA E VERMELHA ============================
/// Redesenhada em 2026-09-03 na mesma lingua da Learning (ver MenuJogo.Pecas.cs): cada secao virou
/// um <see cref="Cartao"/>, os avisos longos viraram notas curtas, os verbs vieram em cartoes por
/// tema (a mesma tabela-por-nome da aba Other), a fileira de botoes do clima passou a QUEBRAR LINHA
/// em vez de alargar o painel (era ela que empurrava o menu de 760 pra 880 px so nesta aba), e a
/// zona de perigo ganhou a borda em <see cref="Tema.Perigo"/>.
///
/// O QUE NAO MUDOU, e nao pode mudar: os textos de todo botao, os placeholders e o `MaxLength` de
/// cada campo, os verbs que cada clique manda e os campos guardados fora da pagina. A `--diagadmin`,
/// a `--diagmudez` e a `--diagtecla` acham esses controles por texto.
/// ==================================================================================================
/// </summary>
public partial class MenuJogo
{
	// =====================================================================
	// ADMIN -- os verbs, mais o que eles nao dao conta de fazer
	// =====================================================================
	/// <summary>
	/// O QUE O ADMIN DIGITOU, guardado FORA da pagina.
	///
	/// A pagina inteira e destruida e remontada quando a assinatura muda (ver
	/// <see cref="Assinatura"/>), e uma <c>LineEdit</c> destruida leva o texto junto. Guardando
	/// aqui, a remontagem devolve o que estava escrito -- que e o que qualquer um espera de um
	/// campo de texto, e o que faz a diferenca entre "digitei e sumiu" e um painel usavel.
	/// </summary>
	private string _avisoDigitado = "", _contaDigitada = "", _textoDoAlvo = "";

	/// <summary>O verb de admin que apertaram SEM alvo e espera que alguem seja escolhido na lista de online.</summary>
	private (string Cmd, string Rotulo)? _alvoPedido;

	/// <summary>
	/// O CODIGO DA LIMPEZA TOTAL, digitado. Fora da pagina pelo mesmo motivo dos tres acima -- e com
	/// um agravante proprio: aqui o campo tem PRAZO de um minuto, e perder o que foi digitado a cada
	/// remontagem transformaria a confirmacao numa corrida contra o relogio do menu.
	///
	/// Zerado quando chega uma previa nova (ver <see cref="AoLimpeza"/>): codigo de outra lista nao
	/// pode ficar de bobeira num campo que confirma o apagamento do servidor.
	/// </summary>
	private string _codigoDaLimpeza = "";

	/// <summary>Ja pedi a lista de contas nesta sessao? Ver o comentario em <see cref="PainelDeContas"/>.</summary>
	private bool _pediContas;

	/// <summary>(v0.3.0) Ja perguntei o modo das racas nesta sessao? O mesmo desenho do <see cref="_pediContas"/>.</summary>
	private bool _pediModoDeRacas;

	/// <summary>
	/// (2026-12-06, o pedido 300) Os ganhos ate a derrota do Vegeta como o servidor respondeu ("porcento|1"), se ja perguntei nesta sessao, e o que
	/// o admin digitou e ainda nao salvou. Guardados aqui porque a lista das escolhas do cliente e uma so: a das sagas toma o lugar da resposta
	/// (e a resposta, o da lista das sagas: depois de um "Salvar" ou de um "Atualizar" a lista so volta pelo "Ver as sagas"). A resposta e
	/// guardada quando CHEGA (<see cref="AoEscolhasDoGanhoDaSaga"/>), e cada uma que chega conta uma vez pra assinatura da aba.
	/// </summary>
	private string? _ganhoDaSagaVisto, _ganhoDaSagaDigitado;
	private bool _pediGanhoDaSaga;
	private int _ganhoDaSagaVez;

	/// <summary>
	/// (2026-12-08, o pedido 323) O BP inicial de raca e classe como o servidor respondeu ("1"/"0"), se ja perguntei nesta sessao, e quantas
	/// respostas chegaram (pra assinatura da aba) -- a mesma razao dos ganhos ate a derrota do Vegeta, logo acima.
	/// </summary>
	private string? _bpInicialVisto;
	private bool _pediBpInicial;
	private int _bpInicialVez;

	/// <summary>
	/// (2026-12-11, o pedido 369) As escolhas do proximo mundo como o servidor respondeu (os quatro valores, na ordem das chaves), se ja
	/// perguntei nesta sessao, e quantas respostas chegaram (pra assinatura da aba) -- a razao do BP inicial, logo acima.
	/// </summary>
	private string[]? _proximoMundoVisto;
	private bool _pediProximoMundo;
	private int _proximoMundoVez;

	/// <summary>O clima escolhido no painel de admin, e a forca dele. Sobrevivem ao redesenho.</summary>
	// Nasce em `Limpo`: quem abre esta aba quase sempre quer TIRAR o clima (ver o Oozaru, que so
	// aparece com a lua livre), nao por chuva. Por chuva e a excecao, e a excecao pode dar um clique.
	private Jandirus.Core.World.TipoDeClima _climaEscolhido = Jandirus.Core.World.TipoDeClima.Limpo;
	private float _forcaEscolhida = 1f;

	// =====================================================================
	// A TABELA DE TEMAS DOS VERBS DE ADMIN
	// =====================================================================
	/// <summary>
	/// A ORDEM DOS CARTOES de verbs de admin. Segue as secoes em que `VerbosDoJogo.Registrar` os
	/// declara ("corpo do alvo", "ir e trazer", "enxergar", "punir", "dar", "mundo e servidor", a
	/// destruicao de planeta) -- e a ordem em que eles fazem sentido de ler, e a que o chat do
	/// servidor tambem usa. "Diversos" por ultimo, pra verb novo que ninguem pendurou.
	/// </summary>
	private static readonly string[] OrdemDosGruposDeAdmin =
	[
		"Corpo do alvo", "Ir e trazer", "Enxergar", "Punir", "Dar", "Mundo e servidor", "Planeta", "Torneio", "Bills e Whis", Diversos,
	];

	/// <summary>VERB DE ADMIN -> TEMA, pelo nome (os literais de `VerbosDoJogo.Registrar`).</summary>
	private static readonly Dictionary<string, string> GrupoDeAdminPorNome = new(StringComparer.OrdinalIgnoreCase)
	{
		["Heal"] = "Corpo do alvo",
		["Revive Target"] = "Corpo do alvo",
		["Knock Out Target"] = "Corpo do alvo",
		["Kill Target"] = "Corpo do alvo",
		["Heal Everyone"] = "Corpo do alvo",
		["Knock Out Everyone Here"] = "Corpo do alvo",
		["God Mode"] = "Corpo do alvo",
		["Revive Everyone"] = "Corpo do alvo",

		["Go To Target"] = "Ir e trazer",
		["Bring Target"] = "Ir e trazer",
		["Bring Everyone"] = "Ir e trazer",
		["Send Target To Spawn"] = "Ir e trazer",
		["Goto Spawn"] = "Ir e trazer",
		["Release From Time Chamber"] = "Ir e trazer",
		["Ir Para A Estrela"] = "Ir e trazer",
		["Ir Para O Mundo Divino"] = "Ir e trazer",
		["Ir Para A Sala Do Tempo"] = "Ir e trazer",

		["Assess Target"] = "Enxergar",
		["Assess All"] = "Enxergar",
		["Who (admin)"] = "Enxergar",
		["Races"] = "Enxergar",
		["IPs"] = "Enxergar",
		["Galaxy Status"] = "Enxergar",

		["Boot Target"] = "Punir",
		["Mute Target"] = "Punir",
		["Unmute All"] = "Punir",

		["Give Milestone"] = "Dar",
		["Give Milestone to Everyone"] = "Dar",
		["Master Current Form"] = "Dar",
		["Awaken God Ki"] = "Dar",

		["Toggle Invisible"] = "Mundo e servidor",
		["Restore Scenery"] = "Mundo e servidor",
		["Save All"] = "Mundo e servidor",
		["Weather Report"] = "Mundo e servidor",
		["Release Weather"] = "Mundo e servidor",
		["Clear Weather"] = "Mundo e servidor",
		["Delete Target NPC"] = "Mundo e servidor",
		["Delete Admin NPCs"] = "Mundo e servidor",

		["Villain (target)"] = "Planeta",
		["Kill This Planet (slow)"] = "Planeta",
		["Destroy This Planet"] = "Planeta",
		["Abort Planet Death"] = "Planeta",
		["Restore Planet"] = "Planeta",

		["Torneio: Forcar Terra"] = "Torneio",
		["Torneio: Forcar Outro Mundo"] = "Torneio",
		["Torneio: Pular Espera"] = "Torneio",
		["Torneio: Inscrever Alvo"] = "Torneio",
		["Torneio: Agenda"] = "Torneio",
		["Torneio: Terra Em 1 Min"] = "Torneio",
		["Torneio: Outro Mundo Em 1 Min"] = "Torneio",
		["Torneio: Cancelar"] = "Torneio",

		["Bills: Estado"] = "Bills e Whis",
		["Bills: Avancar A Historia"] = "Bills e Whis",
		["Bills: Ir Para A Casa"] = "Bills e Whis",
		["Bills: Aguentar A Casa"] = "Bills e Whis",
		["Bills: Recomecar A Historia"] = "Bills e Whis",
	};

	private static string GrupoDeAdmin(Verbo v) =>
		GrupoDeAdminPorNome.TryGetValue(v.Nome, out string? grupo) ? grupo : Diversos;

	/// <summary>
	/// O PAINEL DE CLIMA DA ABA ADMIN -- forcar o ceu pra poder OLHAR o efeito.
	///
	/// ============================ POR QUE ISTO NAO E UM VERB DA LISTA ============================
	/// Os verbs da lista sao botoes sem argumento. Clima pede DOIS (qual e quao forte), e a
	/// alternativa seria um verb por tipo -- onze botoes chamados "Force Rain", "Force Snow"... que
	/// e o tipo de lista que ninguem le. Um seletor com um botao diz a mesma coisa em uma linha, e
	/// e o mesmo caminho que o painel de contas ja usa pra promover por nome.
	/// =============================================================================================
	///
	/// A LISTA MOSTRA O QUE CAI AQUI PRIMEIRO. Todo tipo continua escolhivel (forcar neve em Vampa
	/// e exatamente o tipo de coisa que se quer poder fazer pra conferir o desenho da neve), mas o
	/// que pertence ao planeta vem em cima e sem marca -- e o resto vem marcado com um ponto.
	/// </summary>
	private void PainelDoClima(GameClient cli)
	{
		VBoxContainer corpo = Cartao("Clima deste planeta");

		Jandirus.Core.World.ClimaDoPlaneta daqui = World.Instancia?.ClimaDoLugar
											   ?? Jandirus.Core.World.ClimaDoPlaneta.Nenhum;
		Jandirus.Core.World.EstadoDoClima agora = World.Instancia?.TempoQueFaz ?? default;

		// SEM A PORCENTAGEM AQUI. Ela muda a cada quadro durante a transicao e esta pagina so se
		// remonta quando o TIPO muda -- o numero ficaria congelado mentindo. Quem quer o valor
		// vivo usa o verb "Weather Report", que imprime no chat na hora em que se pede.
		// (2026-11-25, o pedido 253) O CEU LIMPO FORCADO E DITO COMO FORCADO: e o "ceu limpo" do seletor, cravado por 20 min. Sem a
		// marca esta linha ficava igual a do ceu limpo natural, que pode sortear chuva no bloco seguinte -- e forcar o ceu limpo num
		// ceu que ja estava limpo nao mudava nada aqui.
		Linha("Agora", agora.Ativo
			? Jandirus.Core.World.Clima.Nome(agora.Tipo) + (agora.Forcado ? " (forcado)" : " (natural)")
			: "ceu limpo" + (agora.Forcado && agora.Tipo == Jandirus.Core.World.TipoDeClima.Limpo ? " (forcado)" : ""), null, corpo);

		// ---- o seletor ----
		var escolha = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		var ordem = new List<Jandirus.Core.World.TipoDeClima>();
		foreach (Jandirus.Core.World.TipoDeClima t in Enum.GetValues<Jandirus.Core.World.TipoDeClima>())
		{
			// ============================ "LIMPO" E UM CLIMA, NAO O BOTAO DE SOLTAR ============================
			// Isto pulava o `Limpo` com o argumento de que "limpo e o botao de soltar". Nao e: soltar
			// devolve o ceu ao SORTEIO -- ele pode cair em chuva no quadro seguinte. Forcar limpo e
			// outra coisa: e cravar que nao ha clima nenhum e ele FICA assim.
			//
			// O dono precisou disso e nao tinha: "kd a opçao q pedi de clima limpo, limpar qualquer
			// clima e deixar sem efeito de clima pra deixar a lua livre". Sem forcar limpo, testar o
			// Oozaru dependia de o sorteio colaborar -- e o sorteio nao colabora sob demanda.
			// ================================================================================================
			ordem.Add(t);
		}
		ordem.Sort((a, b) =>
		{
			bool na = Array.IndexOf(daqui.Permitidos, a) >= 0, nb = Array.IndexOf(daqui.Permitidos, b) >= 0;
			return na == nb ? string.CompareOrdinal(a.ToString(), b.ToString()) : na ? -1 : 1;
		});

		for (int i = 0; i < ordem.Count; i++)
		{
			bool nativo = Array.IndexOf(daqui.Permitidos, ordem[i]) >= 0;
			escolha.AddItem(Jandirus.Core.World.Clima.Nome(ordem[i]) + (nativo ? "" : "  ·"), i);
			if (ordem[i] == _climaEscolhido) escolha.Selected = i;
		}
		escolha.TooltipText = "os marcados com · nao caem aqui naturalmente -- forcar continua valendo";
		escolha.ItemSelected += i => _climaEscolhido = ordem[(int)i];

		var seletor = new HBoxContainer();
		seletor.AddThemeConstantOverride("separation", 6);
		seletor.AddChild(escolha);

		// ---- a forca ----
		var forca = new HSlider
		{
			MinValue = 10, MaxValue = 100, Step = 5, Value = _forcaEscolhida * 100,
			CustomMinimumSize = new Vector2(120, 0),
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
			TooltipText = "quao forte: garoa a temporal",
		};
		var rotuloForca = new Label { Text = $"{_forcaEscolhida:P0}", CustomMinimumSize = new Vector2(46, 0) };
		forca.ValueChanged += v =>
		{
			_forcaEscolhida = (float)v / 100f;
			rotuloForca.Text = $"{_forcaEscolhida:P0}";
		};
		seletor.AddChild(forca);
		seletor.AddChild(rotuloForca);
		corpo.AddChild(seletor);

		// ---- os botoes, numa fileira que QUEBRA LINHA ----
		// HFlow E NAO HBox: com os quatro botoes atras do seletor, a HBox de antes tinha ~880 px de
		// largura MINIMA e alargava o painel inteiro so nesta aba (o menu e 760 px). A fileira que
		// quebra cabe em qualquer largura, e o painel para de mudar de tamanho conforme a aba.
		var botoes = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		botoes.AddThemeConstantOverride("h_separation", 6);
		botoes.AddThemeConstantOverride("v_separation", 4);

		var bForcar = new Button
		{
			Text = "Forcar",
			TooltipText = "poe este clima nesta zona por 20 min. Vale pra todo mundo que esta aqui.",
		};
		// A FORCA VAI NO MESMO ARGUMENTO, depois de uma barra -- o canal de verb leva UMA string, e
		// e o mesmo formato que `admin_marco` ja usa ("id|quantos").
		bForcar.Pressed += () => cli.SendVerbo("admin_clima",
			$"{_climaEscolhido}|{_forcaEscolhida.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}");
		botoes.AddChild(bForcar);

		var bSoltar = new Button
		{
			Text = "Voltar ao natural",
			Disabled = !agora.Forcado,
			TooltipText = "solta o ceu: o clima volta a ser sorteado pelo relogio do mundo",
		};
		bSoltar.Pressed += () => cli.SendVerbo("admin_clima_natural");
		botoes.AddChild(bSoltar);

		// ============================ O CEU DO OOZARU ============================
		// Fica NESTA fileira, ao lado do clima, porque as duas coisas sao a mesma pergunta pro
		// testador: "por que o botao de olhar pra lua nao aparece?". A resposta e sempre uma das
		// duas -- ou nao e lua cheia, ou o ceu esta encoberto -- e ter os dois botoes juntos
		// responde as duas sem o testador precisar saber qual era.
		// ====================================================================
		var bLua = new Button
		{
			Text = "Lua cheia agora",
			TooltipText = "adianta o relogio do mundo ate a proxima noite de lua cheia NESTA zona "
						+ "(o clima continua como esta -- se estiver encoberta, limpe ao lado)",
		};
		bLua.Pressed += () => cli.SendVerbo("admin_lua_cheia");
		botoes.AddChild(bLua);

		// O IRMAO DELE, e ele fica aqui pelo mesmo argumento do bloco acima: a pergunta do testador
		// tambem e sobre o ceu, so que a mais banal ("por que nao da pra ver nada?"). Um dia inteiro
		// dura 24 minutos, entao metade das rodadas cai no escuro -- e julgar cor de cabelo no escuro
		// foi exatamente o que aconteceu na bancada `--diagolhada`. Ver `GameServer.AdminMeioDia`.
		var bDia = new Button
		{
			Text = "Meio-dia agora",
			TooltipText = "adianta o relogio do mundo ate o proximo meio-dia NESTA zona -- pra julgar "
						+ "cor (o clima continua como esta: meio-dia sob tempestade tambem e escuro)",
		};
		bDia.Pressed += () => cli.SendVerbo("admin_meio_dia");
		botoes.AddChild(bDia);

		corpo.AddChild(botoes);

		// UMA NOTA SO, e as duas sao excludentes: ou o lugar tem clima proprio (e a nota diz qual
		// cai aqui), ou nao tem (e a nota diz que forcar funciona mesmo assim).
		if (!daqui.Existe)
			Nota("Este lugar não tem clima próprio (o `HasWeather=0` do DM) -- mas forçar funciona.", corpo);
		else if (daqui.Permitidos.Length > 0)
			Nota("Cai aqui naturalmente: " + string.Join(", ", daqui.Permitidos.Select(Jandirus.Core.World.Clima.Nome)), corpo);
	}

	/// <summary>
	/// O NOME DA ESCADA em portugues, pros cabecalhos do painel de formas.
	///
	/// ============================ POR QUE O `_ =>` DEVOLVE O NOME DO ENUM ============================
	/// Porque linha nova tem que APARECER no painel no mesmo dia em que entra no Core, nem que seja
	/// com o nome cru ("LegendaryPrimal"). Um `_ => ""` -- ou pior, um dicionario que so contivesse as
	/// dez de hoje -- daria um cabecalho vazio (ou uma excecao) e as formas da linha nova ficariam
	/// penduradas em lugar nenhum. Feio e visivel vence bonito e ausente numa ferramenta de teste.
	/// ==============================================================================================
	/// </summary>
	private static string NomeDaLinha(Jandirus.Core.Forms.LinhaDeForma l) => l switch
	{
		Jandirus.Core.Forms.LinhaDeForma.Saiyajin => "Saiyajin",
		Jandirus.Core.Forms.LinhaDeForma.Futuro => "Futuro",
		Jandirus.Core.Forms.LinhaDeForma.Legendary => "Legendary",
		Jandirus.Core.Forms.LinhaDeForma.LegendaryPrimal => "Legendary Primal",
		Jandirus.Core.Forms.LinhaDeForma.GodKi => "Ki divino",
		Jandirus.Core.Forms.LinhaDeForma.GodKiRose => "Ki divino · Rose",
		Jandirus.Core.Forms.LinhaDeForma.Mistico => "Potential Unleashed",   // (2026-10-23) o nome na tela da forma (o dono); o id da linha fica
		Jandirus.Core.Forms.LinhaDeForma.UltraInstinct => "Ultra Instinto",
		Jandirus.Core.Forms.LinhaDeForma.UltraEgo => "Ultra Ego",
		Jandirus.Core.Forms.LinhaDeForma.Oozaru => "Oozaru (fera)",
		// AS QUATRO LINHAS RACIAIS. O `_ =>` ja as mostrava com o nome cru do enum ("FrostDemon"),
		// que e o que este metodo promete no cabecalho -- mas "cru" era pra ser o estado do PRIMEIRO
		// dia da linha, e nao o definitivo.
		Jandirus.Core.Forms.LinhaDeForma.FrostDemon => "Frost Demon",
		Jandirus.Core.Forms.LinhaDeForma.Namekuseijin => "Namekuseijin",
		Jandirus.Core.Forms.LinhaDeForma.Heran => "Heran",
		Jandirus.Core.Forms.LinhaDeForma.Alien => "Alien",
		Jandirus.Core.Forms.LinhaDeForma.Tensao => "Tensão (Humano)",
		Jandirus.Core.Forms.LinhaDeForma.SuperMajin => "Super Majin (Majin)",
		_ => l.ToString(),
	};

	/// <summary>
	/// FORCAR QUALQUER FORMA, E SOLTAR O KI -- as duas ferramentas de teste que o dono pediu
	/// ("forçar me transformar em qualquer transformaçao do jogo pra eu testar, assim como uma opçao
	/// de liberar as skills de ki pra eu ja poder usar aura etc").
	///
	/// ============================ A LISTA SAI DO CATALOGO, NUNCA DA MAO ============================
	/// Um botao por entrada de <see cref="Jandirus.Core.Forms.Catalogo.Todas"/>. E a mesma razao de o
	/// catalogo existir: "uma forma nova e uma entrada nova aqui e mais nada". Uma lista escrita a mao
	/// aqui seria a 37a coisa a lembrar de atualizar, e a que ninguem lembraria -- a forma nova
	/// simplesmente nao teria como ser testada, calada. O rotulo e o `Nome` e a dica de mouse e o
	/// `Desc`; os dois ja estao no dado.
	///
	/// ============================ POR QUE BOTAO E NAO UM SELETOR ============================
	/// O painel de clima ao lado usa <c>OptionButton</c> porque clima pede DOIS argumentos (qual e quao
	/// forte) -- escolher e so metade do gesto. Forma pede UM, e um seletor transformaria "quero ver o
	/// Blue" em abrir-rolar-escolher-fechar-clicar. Com botao e um clique. Sao 35 deles, e e por isso
	/// que vem AGRUPADOS: 35 numa fila e uma lista que ninguem le.
	///
	/// ============================ O AGRUPAMENTO E O MESMO DO SERVIDOR ============================
	/// Por <see cref="Jandirus.Core.Forms.LinhaDeForma"/>, e dentro dela por `Ordem` -- identico ao
	/// `ListarFormas` que responde ao `admin_forma` sem argumento. A pergunta que o admin faz e sempre
	/// "quais sao os degraus da escada X", e as duas respostas do jogo (a do chat e a da aba) dizerem a
	/// mesma coisa na mesma ordem e o que impede uma de parecer errada.
	///
	/// O `GroupBy` respeita a ordem de DECLARACAO do catalogo, que ja e a ordem em que as linhas fazem
	/// sentido de ler (Saiyajin primeiro, Oozaru por ultimo). Nao ha sort de linha aqui de proposito:
	/// alfabetico jogaria "Futuro" antes de "Saiyajin", e o catalogo e quem sabe a ordem boa.
	/// =============================================================================================
	/// </summary>
	private void PainelDeFormas(GameClient cli)
	{
		VBoxContainer corpo = Cartao("Forçar transformação");

		// ---------------------------------------------------------- em QUEM cai
		// "alvoId|forma", o mesmo formato do `admin_skill_dar` -- e o `PorNome` do servidor devolve
		// nulo pro id 0, entao SEM alvo marcado o verb cai em quem clicou. Nao ha estado novo aqui:
		// a caixa de "aplicar no alvo" seria um campo a manter sincronizado com uma verdade que o
		// `cli.AlvoId` ja carrega. A nota abaixo so LE essa verdade -- e como `AlvoId` esta na
		// assinatura da aba (ver `Assinatura`), marcar alguem remonta a pagina e a nota acompanha.
		bool noAlvo = cli.AlvoId != 0;
		Nota(noAlvo
			? "Cai no CORPO MARCADO (o do duplo clique), e não em você. "
			: "Cai em VOCÊ (marque alguém com duplo clique pra empurrar outro corpo). ", corpo)
			.Text += "Ignora BP, maestria, linhagem, classe, raça e Ki: as formas que interessa testar SÃO as "
				   + "trancadas. O Ki entra cheio e a cinemática toca pela regra normal; a fera (Oozaru) não "
				   + "aparece marcada e precisa de rabo inteiro pra durar mais que um tique.";

		Jandirus.Core.Forms.FormaDef? defAtual =
			Jandirus.Core.Forms.Catalogo.PorRede(_atributos.FormaAtual);
		// A MARCA SO VALE PRA MIM: `FormaAtual` e a MINHA ficha. Com alvo marcado, o "em uso" seria
		// uma mentira sobre o corpo errado -- entao ela some.
		string atual = noAlvo ? "" : defAtual?.Id ?? Jandirus.Core.Forms.Catalogo.IdBase;

		// ---------------------------------------------------------- a linha de cima
		var topo = new HBoxContainer();
		topo.AddThemeConstantOverride("separation", 6);

		var bBase = new Button
		{
			Text = "Voltar ao normal",
			TooltipText = "forca a forma base -- desfaz TAMBEM o Oozaru, que e um estado paralelo "
						+ "a escada e nao sai com o X",
		};
		bBase.Pressed += () => cli.SendVerbo("admin_forma",
			$"{cli.AlvoId}|{Jandirus.Core.Forms.Catalogo.IdBase}");
		topo.AddChild(bBase);

		var bKi = new Button
		{
			Text = "Liberar skills de Ki",
			TooltipText = "da o Basic Ki Control e o degrau que acende o canPower: segurar C passa a "
						+ "carregar (aura), e a barra de poder e o Relaxar aparecem na aba Ki",
		};
		bKi.Pressed += () => cli.SendVerbo("admin_liberar_ki", cli.AlvoId.ToString());
		topo.AddChild(bKi);

		corpo.AddChild(topo);

		// ---------------------------------------------------------- uma faixa por escada
		foreach (var linha in Jandirus.Core.Forms.Catalogo.Todas
			.Where(d => d.Id != Jandirus.Core.Forms.Catalogo.IdBase)
			.GroupBy(d => d.Linha))
		{
			var faixa = new HBoxContainer();

			var rotulo = new Label
			{
				Text = NomeDaLinha(linha.Key),
				CustomMinimumSize = new Vector2(140, 0),
				VerticalAlignment = VerticalAlignment.Center,
			};
			rotulo.AddThemeColorOverride("font_color", Tema.TextoFraco);
			rotulo.AddThemeFontSizeOverride("font_size", 12);
			faixa.AddChild(rotulo);

			// HFlow E NAO HBox: a linha Futuro tem dez degraus de nome comprido ("Future Super
			// Saiyajin 10") e o painel nao rola na horizontal (`HorizontalScrollMode.Disabled`) --
			// numa HBox os ultimos botoes ficariam espremidos a zero e sem como clicar.
			var botoes = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };

			foreach (Jandirus.Core.Forms.FormaDef d in linha.OrderBy(d => d.Ordem))
			{
				bool emUso = d.Id == atual;
				var b = new Button
				{
					// ============================ AQUI E `d.Nome` CRU, E DE PROPOSITO ============================
					// A aba Formas passa pelo `Catalogo.NomeDe` porque ela fala da ficha de quem esta
					// olhando. Este painel nao: cada botao age sobre `cli.AlvoId`, que pode ser OUTRO
					// jogador -- e a maestria dele nao chega neste cliente (ver `Catalogo.NomeDe`, e o
					// motivo de o `S2C.Forma` carregar um bit e nao um numero). Nomear o botao pela
					// maestria do ADMIN seria escrever na tela um fato sobre a pessoa errada.
					//
					// Entao o que este painel mostra e a ENTRADA do catalogo, que e o que ele manipula:
					// "Super Saiyajin" e a forma, e o "Grade 4" e um estado dela que so o dono da barra
					// tem. Foi por isto que a linha Legendary foi resolvida por RENOME de entrada -- ver
					// o cabecalho da forma `legendary` em `Formas.cs`.
					// ========================================================================================
					Text = (emUso ? "● " : "") + d.Nome,
					// A DICA E O `Desc` DO CATALOGO, palavra por palavra. Escrever outra aqui seria uma
					// segunda descricao da mesma forma pra envelhecer sozinha.
					TooltipText = d.Desc,
				};
				b.AddThemeFontSizeOverride("font_size", 12);
				if (emUso) b.AddThemeColorOverride("font_color", Tema.Destaque);

				// COPIA LOCAL do id: o que a lambda leva pro clique tem que ser o id DESTE botao, e nao
				// o que a variavel do laco calhar de valer depois. (Em C# moderno a variavel de
				// `foreach` ja e por iteracao -- a copia e pra deixar visivel que a captura e de uma
				// STRING e do `cli`, e de mais nada: nada aqui prende o menu vivo depois do relog.)
				string id = d.Id;
				b.Pressed += () => cli.SendVerbo("admin_forma", $"{cli.AlvoId}|{id}");
				botoes.AddChild(b);
			}

			faixa.AddChild(botoes);
			corpo.AddChild(faixa);
		}
	}

	/// <summary>
	/// A ABA DE ADMIN.
	///
	/// ============================ POR QUE ELA NAO E SO A LISTA DE VERBS ============================
	/// A maioria dos verbs de admin do original age sobre alguem que esta na tela, e pra esses o
	/// alvo marcado por duplo clique resolve (e melhor que o `input()` bloqueante do BYOND: nome
	/// se repete e nome se digita errado).
	///
	/// Dois nao cabem nesse molde:
	///   * ANUNCIAR pede um TEXTO, que nenhum botao carrega.
	///   * PROMOVER pede uma CONTA, e a conta que o dono quer promover costuma estar OFFLINE --
	///     nao ha o que marcar com duplo clique. Foi exatamente o pedido: "permita o adm dar
	///     administrador a um dos perfis criados no server".
	///
	/// Por isso os paineis: um cartao de aviso, o clima e as formas (o kit de olhar o jogo), as
	/// contas do servidor com o que cada uma e, o alvo marcado, so entao os verbs -- e a zona de
	/// perigo POR ULTIMO.
	/// ==============================================================================================
	/// </summary>
	private void AbaAdmin()
	{
		if (GameClient.Instance is not { } cli) { ListaDeVerbos(Verbos.Admin); return; }

		// ------------------------------------------------- quem leva o verb? (so enquanto um verb espera alvo)
		// NO TOPO, porque e a pergunta que o clique acabou de fazer: quem apertou "Kill Target" sem
		// ninguem marcado esta olhando pra isto agora.
		if (_alvoPedido is { } pedido) PainelDeEscolhaDeAlvo(cli, pedido);

		// ------------------------------------------------- anunciar
		VBoxContainer anunciar = Cartao("Aviso ao servidor");
		var aviso = new LineEdit
		{
			PlaceholderText = "escreva e aperte Enter (ou o botao)",
			Text = _avisoDigitado,
			// O TETO E O DO FIO, e nao um gosto de interface: o argumento de um verb cabe em
			// `Protocol.MaxArgDeVerbo` bytes, e acima disso o leitor do servidor devolve string
			// VAZIA em vez de truncar. Sem este limite, o aviso longo sumia e o servidor
			// respondia "escreva o aviso antes" -- acusando quem tinha escrito.
			MaxLength = Protocol.MaxArgDeVerbo,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		aviso.TextChanged += t => _avisoDigitado = t;
		void Anunciar()
		{
			if (_avisoDigitado.Trim().Length == 0) return;
			cli.SendVerbo("admin_anunciar", _avisoDigitado.Trim());
			_avisoDigitado = "";
			aviso.Text = "";
		}
		aviso.TextSubmitted += _ => Anunciar();

		var linhaAviso = new HBoxContainer();
		linhaAviso.AddThemeConstantOverride("separation", 6);
		linhaAviso.AddChild(aviso);
		var bAviso = new Button { Text = "Anunciar", TooltipText = "o `Announce` do original: uma linha pra todo mundo" };
		bAviso.Pressed += Anunciar;
		linhaAviso.AddChild(bAviso);
		anunciar.AddChild(linhaAviso);

		// ------------------------------------------------- clima
		PainelDoClima(cli);

		// ------------------------------------------------- formas e Ki
		// LOGO DEPOIS DO CLIMA de proposito: as tres coisas respondem a mesma pergunta de testador
		// ("por que nao consigo ver isto?"). Lua cheia e ceu limpo destravam o Oozaru; forcar forma
		// destrava o resto; liberar Ki destrava a aura. Juntas, elas sao o kit de olhar o jogo.
		PainelDeFormas(cli);

		// ------------------------------------------------- contas
		PainelDeContas(cli);

		// ------------------------------------------------- (v0.3.0) as racas dos personagens novos
		PainelDoModoDeRacas(cli);

		// ------------------------------------------------- (2026-10-31, o pedido 195) as Esferas do Dragao por jogador
		PainelDasEsferasPorJogador(cli);

		// ------------------------------------------------- (2026-11-01, o pedido 213) os custos do Outro Mundo
		PainelDosCustosDoAlem(cli);

		// ------------------------------------------------- (2026-12-06, o pedido 300) os ganhos ate a derrota do Vegeta
		PainelDoGanhoDaSaga(cli);

		// ------------------------------------------------- (2026-12-08, o pedido 323) o BP inicial de raca e classe
		PainelDoBpInicial(cli);

		// ------------------------------------------------- os planetas destruidos
		PainelDosPlanetasDestruidos(cli);

		// ------------------------------------------------- (2026-10-18) as sagas: resetar uma
		PainelDasSagas(cli);

		// ------------------------------------------------- o que precisa de alvo E de texto
		PainelDoAlvo(cli);

		// ------------------------------------------------- os verbs, em cartoes por tema
		ListaDeVerbos(Verbos.Admin);

		// ------------------------------------------------- a zona de perigo
		// POR ULTIMO, e isso e a unica coisa que a posicao dela pode fazer de util: e preciso
		// ROLAR ATE O FIM da aba mais longa do jogo pra ver o botao que apaga o servidor. Nao e
		// seguranca (a seguranca sao os dois passos e o codigo), e afastar a mao.
		PainelDePerigo(cli);
	}

	/// <summary>
	/// (v0.3.0) AS RACAS DOS PERSONAGENS NOVOS -- o modo do servidor (item 34 do pedido 15): *"na aba de adm no meu P vai ter a
	/// opçao de mudar essa config mesmo dps do server ter sido criado"*. O modo de agora vem do servidor (`S2C.ModoDeRacas`,
	/// perguntado uma vez por menu), e cada botao manda o verb `admin_modo_racas` -- quem confere a permissao e o servidor.
	/// </summary>
	private void PainelDoModoDeRacas(GameClient cli)
	{
		VBoxContainer corpo = Cartao("Raças dos personagens novos");
		if (cli.ModoDeRacas is not { } modo)
		{
			Nota("perguntando ao servidor...", corpo);
			if (!_pediModoDeRacas) { _pediModoDeRacas = true; cli.SendVerbo("admin_modo_racas"); }
			return;
		}

		bool sorteia = modo == Jandirus.Core.Races.ModoDeRacas.Aleatorio;
		Nota(sorteia
			? "Hoje: RAÇAS ALEATÓRIAS -- a raça inicial de quem cria personagem é sorteada (Alien 22%, Terráqueo 20%, "
			  + "Namekuseijin 18%, Saiyajin 15%, Frost Demon 8%, Majin 4%, as outras treze 1% cada)."
			: "Hoje: MODO PADRÃO -- cada jogador escolhe a raça do personagem novo.", corpo);
		Nota("Vale para os personagens criados daqui pra frente; quem já tem personagem fica com ele.", corpo);

		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 6);
		foreach ((string rotulo, string arg, bool aleatorio) in new[] { ("Modo padrão", "padrao", false), ("Raças aleatórias", "aleatorio", true) })
		{
			bool atual = aleatorio == sorteia;
			var b = new Button
			{
				Text = rotulo,
				Disabled = atual,
				TooltipText = atual ? "é o modo de agora" : $"os personagens novos passam a: {rotulo.ToLowerInvariant()}",
			};
			b.Pressed += () => cli.SendVerbo("admin_modo_racas", arg);
			linha.AddChild(b);
		}
		corpo.AddChild(linha);
	}

	/// <summary>
	/// (2026-10-31, o pedido 195) AS ESFERAS DO DRAGAO POR JOGADOR -- o dono: *"faça na aba de adm tem um botao q faz esferas de namek e de
	/// jogadores se tornarem client side assim cada um tendo seu set, ou voltando ao padrao (1 set de cada no server)"*. Dois botoes, um por
	/// modo, e um que pergunta o de agora: a resposta (e a troca) vem pelo chat (`admin_esferas_jogador`). Quem confere a permissao e o
	/// servidor. Ver `GameServer.EsferasPorJogador.cs`.
	/// </summary>
	private void PainelDasEsferasPorJogador(GameClient cli)
	{
		VBoxContainer corpo = Cartao("Esferas do Dragão");
		Nota("Por jogador: cada um tem o próprio set das Esferas de Namek e das estátuas de jogadores -- só vê e só junta as suas sete. "
			 + "As Black Star e as Super Esferas continuam do servidor. Refazer a estátua fica desligado.", corpo);
		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 6);
		foreach ((string rotulo, string arg, string dica) in new[]
				 {
					 ("Por jogador", "ligar", "cada jogador passa a ter o próprio set"),
					 ("Um set no servidor", "desligar", "volta ao padrão: um set de cada, pra todo mundo"),
					 ("Ver o modo", "", "o chat diz o modo de agora"),
				 })
		{
			var b = new Button { Text = rotulo, TooltipText = dica };
			b.Pressed += () => cli.SendVerbo(Jandirus.Server.GameServer.VerboDasEsferasPorJogador, arg);
			linha.AddChild(b);
		}
		corpo.AddChild(linha);
	}

	/// <summary>
	/// (2026-11-01, o pedido 213) OS CUSTOS DO OUTRO MUNDO -- o dono: *"faca custo de reviver, custo de visitar mundo dos vivos morto etc ser
	/// uma config de adm do server, assim n precisando recompilar o jogo"*. Os numeros de agora (os que o servidor mandou, `S2C.CustosDoAlem`),
	/// uma linha por custo, com o campo e o "Salvar" -- o verb `admin_custos_alem chave valor`. Quem confere a permissao, grava o
	/// `servidor.json` e manda os numeros novos pra todo mundo e o servidor.
	/// </summary>
	private void PainelDosCustosDoAlem(GameClient cli)
	{
		VBoxContainer corpo = Cartao("Custos do Outro Mundo");
		Nota("Os preços da mesa do Enma, guardados no servidor.json do servidor: valem na hora, sem recompilar o jogo.", corpo);
		foreach ((string chave, string rotulo, string atual) in new[]
				 {
					 (Jandirus.Core.World.CustosDoAlem.ChaveDoRevive, "Voltar à vida (zeni)",
					  Jandirus.Core.World.CustosDoAlem.Zeni(Jandirus.Core.World.CustosDoAlem.PrecoDoRevive)),
					 (Jandirus.Core.World.CustosDoAlem.ChaveDoHakai, "Quem levou Hakai paga (vezes)",
					  Jandirus.Core.World.CustosDoAlem.MultiplicadorDoHakai.ToString("0.##")),
					 (Jandirus.Core.World.CustosDoAlem.ChaveDoPasse, "Visitar os vivos (zeni)",
					  Jandirus.Core.World.CustosDoAlem.Zeni(Jandirus.Core.World.CustosDoAlem.PrecoDoPasse)),
					 (Jandirus.Core.World.CustosDoAlem.ChaveDosDias, "Dias da visita", Jandirus.Core.World.CustosDoAlem.DiasDoPasse.ToString()),
				 })
		{
			var linha = new HBoxContainer();
			linha.AddThemeConstantOverride("separation", 6);
			linha.AddChild(new Label { Text = rotulo, CustomMinimumSize = new Vector2(210, 0) });
			// O QUE FOI DIGITADO SOBREVIVE AO REDESENHO (a aba se refaz quando a ficha chega) -- como o aviso ao servidor.
			var campo = new LineEdit
			{
				Text = _custosDigitados.GetValueOrDefault(chave, atual),
				MaxLength = 24,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			};
			campo.TextChanged += t => _custosDigitados[chave] = t;
			void Salvar()
			{
				cli.SendVerbo(Jandirus.Server.GameServer.VerboDosCustosDoAlem, $"{chave} {campo.Text.Trim()}");
				_custosDigitados.Remove(chave);
			}
			campo.TextSubmitted += _ => Salvar();
			var salvar = new Button { Text = "Salvar", TooltipText = "grava no servidor e vale na hora, pra todo mundo" };
			salvar.Pressed += Salvar;
			linha.AddChild(campo);
			linha.AddChild(salvar);
			corpo.AddChild(linha);
		}
	}

	/// <summary>(2026-11-01, o pedido 213) O que o admin digitou nos campos dos custos e ainda nao salvou -- sobrevive ao redesenho da aba.</summary>
	private readonly Dictionary<string, string> _custosDigitados = [];

	/// <summary>
	/// (2026-12-06, o pedido 300) OS GANHOS ATE A DERROTA DO VEGETA -- o dono: *"adicione a opcao do adm pode mudar tb o valor do corte (vai ter
	/// como ele escolher a % dos ganhos ate derrota de vegeta, o padrao sendo 1%)"*. O numero de agora vem do servidor pelas escolhas (o verb
	/// `admin_ganho_da_saga` sem argumento responde "porcento|1" com o corte valendo agora), SEM pacote novo -- a impressao digital do protocolo
	/// fica como esta. O campo e o "Salvar" mandam o verb com o numero; quem confere, grava o `servidor.json` e avisa os admins e o servidor.
	/// Ver `Server/GameServer.GanhoDaSaga.cs`.
	/// </summary>
	private void PainelDoGanhoDaSaga(GameClient cli)
	{
		VBoxContainer corpo = Cartao("Ganhos até a derrota do Vegeta");
		Nota("Ganhos de poder até a derrota do Vegeta na Terra, em % (de 0,01 a 100; o padrão é 1).", corpo);
		if (_ganhoDaSagaVisto is not { } visto)
		{
			Nota("perguntando ao servidor...", corpo);
			if (!_pediGanhoDaSaga) { _pediGanhoDaSaga = true; cli.SendVerbo(Jandirus.Server.GameServer.VerboDoGanhoDaSaga); }
			return;
		}

		string[] partes = visto.Split('|');
		double porcento = double.TryParse(partes[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
										  out double lido) ? lido : Jandirus.Core.Stats.CorteDaSaga.PorcentoPadrao;
		Nota(LinhaDoGanhoDaSaga(porcento, partes.Length > 1 && partes[1] == "1"), corpo);

		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 6);
		linha.AddChild(new Label { Text = "Porcentagem dos ganhos", CustomMinimumSize = new Vector2(210, 0) });
		// O QUE FOI DIGITADO SOBREVIVE AO REDESENHO, como nos campos dos custos.
		var campo = new LineEdit
		{
			Text = _ganhoDaSagaDigitado ?? Jandirus.Server.GameServer.PorcentoEscrito(porcento),
			MaxLength = 24,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		campo.TextChanged += t => _ganhoDaSagaDigitado = t;
		void Salvar()
		{
			cli.SendVerbo(Jandirus.Server.GameServer.VerboDoGanhoDaSaga, campo.Text.Trim());
			_ganhoDaSagaDigitado = null;
		}
		campo.TextSubmitted += _ => Salvar();
		var salvar = new Button { Text = "Salvar", TooltipText = "grava no servidor e vale na hora, pra todo mundo" };
		salvar.Pressed += Salvar;
		// os outros admins leem a mudanca no chat; o cartao deles pergunta de novo por aqui
		var atualizar = new Button { Text = "Atualizar", TooltipText = "pergunta ao servidor a porcentagem de agora" };
		atualizar.Pressed += () => cli.SendVerbo(Jandirus.Server.GameServer.VerboDoGanhoDaSaga);
		linha.AddChild(campo);
		linha.AddChild(salvar);
		linha.AddChild(atualizar);
		corpo.AddChild(linha);
	}

	/// <summary>
	/// (2026-12-06, o pedido 300) A RESPOSTA DOS GANHOS E GUARDADA QUANDO CHEGA, e nao quando o cartao e desenhado: a lista das escolhas do
	/// cliente e uma so, e a que chega depois (a das sagas, o menu de um NPC) toma o lugar dela. Lida so no desenho, a resposta que chegasse
	/// com o menu fechado e fosse coberta antes de a aba abrir se perdia, e o cartao ficava em "perguntando ao servidor..." ate o relog (a
	/// pergunta sai uma vez so). Assinado no `_Ready` do menu (`MenuJogo.cs`).
	/// </summary>
	private void AoEscolhasDoGanhoDaSaga(string verbo)
	{
		if (verbo != Jandirus.Server.GameServer.VerboDoGanhoDaSaga || GameClient.Instance?.Escolhas is not { Itens.Count: > 0 } resposta) return;
		_ganhoDaSagaVisto = resposta.Itens[0];
		_ganhoDaSagaVez++;
		AoContas();
	}

	/// <summary>(2026-12-06, o pedido 300) A linha do numero no cartao -- o robo `--diagipecustos` a compara com o numero do servidor.</summary>
	internal static string LinhaDoGanhoDaSaga(double porcento, bool valendo) =>
		$"Hoje: {Jandirus.Server.GameServer.PorcentoEscrito(porcento)}% -- "
		+ (valendo ? "o corte está valendo agora (o Vegeta ainda não foi derrotado)." : "o corte não está valendo agora: os ganhos estão inteiros.");

	/// <summary>
	/// (2026-12-08, o pedido 323) O BP INICIAL DE RACA E CLASSE -- o dono: *"e adicione uma opcao na aba de adm q desativa ou ativa bp inicial de racas e cla
	/// sses, assim ao desativar TODO MUNDO comeca com 10 de bp n importa a classe ou raca"*. O bit de agora vem do servidor pelas escolhas
	/// (o verb `admin_bp_inicial` sem argumento responde "1" ligado, "0" desligado), SEM pacote novo; o botao manda o verb com o
	/// contrario do que vale. No molde do cartao dos ganhos ate a derrota do Vegeta (<see cref="PainelDoGanhoDaSaga"/>). Ver
	/// `Server/GameServer.BpInicial.cs`.
	/// </summary>
	private void PainelDoBpInicial(GameClient cli)
	{
		VBoxContainer corpo = Cartao("BP inicial de raça e classe");
		Nota("Desligado, todo personagem que nascer daqui pra frente começa com 10 de BP, qualquer que seja a raça ou a classe. Quem já "
			 + "existe não muda.", corpo);
		if (_bpInicialVisto is not { } visto)
		{
			Nota("perguntando ao servidor...", corpo);
			if (!_pediBpInicial) { _pediBpInicial = true; cli.SendVerbo(Jandirus.Server.GameServer.VerboDoBpInicial); }
			return;
		}
		bool ligado = visto != "0";
		Nota(LinhaDoBpInicial(ligado), corpo);
		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 6);
		var trocar = new Button { Text = ligado ? "Desligar" : "Ligar", TooltipText = "grava no servidor e vale na hora, pra todo mundo" };
		trocar.Pressed += () => cli.SendVerbo(Jandirus.Server.GameServer.VerboDoBpInicial, ligado ? "0" : "1");
		// os outros admins leem a mudanca no chat; o cartao deles pergunta de novo por aqui
		var atualizar = new Button { Text = "Atualizar", TooltipText = "pergunta ao servidor se está ligado agora" };
		atualizar.Pressed += () => cli.SendVerbo(Jandirus.Server.GameServer.VerboDoBpInicial);
		linha.AddChild(trocar);
		linha.AddChild(atualizar);
		corpo.AddChild(linha);
	}

	/// <summary>(2026-12-08, o pedido 323) A resposta do bit, guardada quando CHEGA -- a razao do <see cref="AoEscolhasDoGanhoDaSaga"/>.</summary>
	private void AoEscolhasDoBpInicial(string verbo)
	{
		if (verbo != Jandirus.Server.GameServer.VerboDoBpInicial || GameClient.Instance?.Escolhas is not { Itens.Count: > 0 } resposta) return;
		_bpInicialVisto = resposta.Itens[0];
		_bpInicialVez++;
		AoContas();
	}

	/// <summary>(2026-12-08, o pedido 323) A linha do bit no cartao -- o robo `--diagipecustos` a compara com o bit do servidor.</summary>
	internal static string LinhaDoBpInicial(bool ligado) => ligado
		? "Hoje: ligado -- cada personagem novo nasce com o BP da raça e da classe dele."
		: "Hoje: desligado -- todo personagem novo nasce com 10 de BP.";

	/// <summary>
	/// (2026-12-11, o pedido 369) O CARTAO "O PROXIMO MUNDO", dentro da Zona de Perigo e antes do "Preparar limpeza": as quatro escolhas que
	/// a proxima limpeza usa (o campeao do wipe, o BP inicial, as racas e o Planeta Vegeta), uma fileira cada, com o "Mudar" que manda o verb
	/// com o valor seguinte. Pergunta sozinho uma vez e guarda a resposta quando ela CHEGA -- o molde do <see cref="PainelDoBpInicial"/>.
	/// Ver `Server/GameServer.Limpeza.cs`.
	/// </summary>
	private void PainelDoProximoMundo(GameClient cli, VBoxContainer corpo)
	{
		corpo.AddChild(Titulo("O próximo mundo", Tema.Texto, 13));
		Nota("Vale só pra próxima limpeza total: depois dela, cada escolha volta a como hoje.", corpo);
		if (_proximoMundoVisto is not { Length: 4 } visto)
		{
			Nota("perguntando ao servidor...", corpo);
			if (!_pediProximoMundo) { _pediProximoMundo = true; cli.SendVerbo(Jandirus.Server.GameServer.VerboDoProximoMundo); }
			return;
		}
		for (int i = 0; i < 4; i++)
		{
			string qual = Jandirus.Server.GameServer.ChavesDoProximoMundo[i], seguinte = ValorSeguinteDoProximoMundo(i, visto[i]);
			var fileira = new HBoxContainer();
			fileira.AddThemeConstantOverride("separation", 6);
			fileira.AddChild(new Label
			{
				Text = Jandirus.Server.GameServer.FraseDoProximoMundo(qual, visto[i]), AutowrapMode = TextServer.AutowrapMode.WordSmart,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			});
			var mudar = new Button { Text = "Mudar", TooltipText = Jandirus.Server.GameServer.FraseDoProximoMundo(qual, seguinte) };
			mudar.Pressed += () => cli.SendVerbo(Jandirus.Server.GameServer.VerboDoProximoMundo, $"{qual} {seguinte}");
			fileira.AddChild(mudar);
			corpo.AddChild(fileira);
		}
		var atualizar = new Button { Text = "Atualizar" };
		atualizar.Pressed += () => cli.SendVerbo(Jandirus.Server.GameServer.VerboDoProximoMundo);
		corpo.AddChild(atualizar);
	}

	/// <summary>(2026-12-11, o pedido 369) O valor que o "Mudar" manda: o sim e o nao no campeao e no Vegeta; "-", "1", "0" e "-" de novo nos outros.</summary>
	internal static string ValorSeguinteDoProximoMundo(int i, string agora) =>
		i is 0 or 3 ? (agora == "0" ? "1" : "0") : agora switch { "-" => "1", "1" => "0", _ => "-" };

	/// <summary>(2026-12-11, o pedido 369) A resposta das escolhas, guardada quando CHEGA -- a razao do <see cref="AoEscolhasDoGanhoDaSaga"/>.</summary>
	private void AoEscolhasDoProximoMundo(string verbo)
	{
		if (verbo != Jandirus.Server.GameServer.VerboDoProximoMundo || GameClient.Instance?.Escolhas is not { Itens.Count: 4 } resposta) return;
		_proximoMundoVisto = [.. resposta.Itens];
		_proximoMundoVez++;
		AoContas();
	}

	/// <summary>Um verb de admin que age sobre alguem precisa escolher na lista? Sem marca, ou com a marca em mim.</summary>
	public static bool PrecisaEscolherAlvo(int alvoId, int meuId) => alvoId == 0 || alvoId == meuId;

	/// <summary>
	/// UM VERB DE ADMIN PEDIU ALVO E NAO HAVIA: guarda o pedido, pede a lista de quem esta online ao
	/// servidor e leva o jogador ate a aba de admin, onde o cartao de escolha aparece no topo. O dono
	/// (2026-09-05): *"caso voce tenha target em si mesmo ou em ninguem, o jogo vai mostrar a lista dos
	/// jogadores online pra voce escolher qual voce vai afetar com esse verb/botao de adm"*.
	/// </summary>
	public void PedirAlvoDeAdmin(string cmd, string rotulo)
	{
		_alvoPedido = (cmd, rotulo);
		GameClient.Instance?.SendVerbo("admin_online");
		if (!Visible) Abrir();
		if (_aba != Verbos.Admin) IrPara(Verbos.Admin); else Redesenhar();
	}

	/// <summary>
	/// O CARTAO "QUEM LEVA «verb»?": um botao por jogador online (eu marcado como "(você)") e o cancelar.
	/// E o `input(... in world)` dos verbs de admin do BYOND, sem travar a tela -- e sem confiar no cliente:
	/// o servidor confere a permissao de novo quando o verb chega.
	/// </summary>
	private void PainelDeEscolhaDeAlvo(GameClient cli, (string Cmd, string Rotulo) pedido)
	{
		VBoxContainer corpo = Cartao($"Quem leva «{pedido.Rotulo}»?", destaque: true);
		corpo.GetParent()?.SetMeta("escolha_de_alvo", pedido.Cmd);
		Nota("Você não marcou ninguém (ou marcou a si mesmo). Escolha na lista de quem está online. "
			+ "Nada é mandado ao servidor até você escolher.", corpo);
		if (cli.Online.Count == 0) Nota("pedindo a lista ao servidor...", corpo);

		var fila = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		fila.AddThemeConstantOverride("h_separation", 6);
		fila.AddThemeConstantOverride("v_separation", 4);
		foreach (GameClient.OnlineInfo o in cli.Online)
		{
			int id = o.Id;
			var b = new Button
			{
				Text = id == cli.LocalId ? $"{o.Nome} (você)" : o.Nome,
				TooltipText = o.Onde.Length > 0 ? $"em {o.Onde}" : "",
			};
			b.Pressed += () =>
			{
				cli.SendVerbo(pedido.Cmd, id.ToString());
				_alvoPedido = null;
				Redesenhar();
			};
			fila.AddChild(b);
		}
		var cancelar = new Button { Text = "cancelar", TooltipText = "desiste do verb; nada e mandado ao servidor" };
		cancelar.Pressed += () => { _alvoPedido = null; Redesenhar(); };
		fila.AddChild(cancelar);
		corpo.AddChild(fila);
	}

	/// <summary>
	/// AS CONTAS DO SERVIDOR, com o que cada uma e, e os botoes de promover/rebaixar e banir/perdoar --
	/// na lista, e por nome pra quem nao esta nela.
	/// </summary>
	private void PainelDeContas(GameClient cli)
	{
		VBoxContainer corpo = Cartao("Contas deste servidor");
		// (2026-11-24, o pedido 246) OS ARQUIVOS DE CONTA QUE NAO ABREM, MARCADOS E PRIMEIRO -- antes a lista so os deixava de fora, e o
		// painel mostrava um servidor sem a conta. Primeiro porque e o que pede atencao, e a lista de contas pode ser comprida. SEM
		// BOTAO: promover, banir e a classe rara responderiam todos que o arquivo nao abre (`GameServer.DizerQueAContaNaoAbre`).
		foreach (GameClient.ContaIlegivelInfo i in cli.ContasIlegiveis)
		{
			// O ARQUIVO E UM NOME, e nome nao se traduz (como a conta, abaixo): so a etiqueta passa pelo `Idioma`
			var arquivo = new Label
			{
				Text = (i.Online ? "● " : "○ ") + i.Arquivo + ".json" + Idioma.T("   [arquivo ilegível]"),
				AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
			};
			arquivo.AddThemeColorOverride("font_color", Tema.Perigo);
			arquivo.AddThemeFontSizeOverride("font_size", 13);
			arquivo.SetMeta("conta_ilegivel", i.Arquivo);
			corpo.AddChild(arquivo);
			Label nota = Nota("      " + Idioma.T("o arquivo existe e não abre como conta. O motivo e o que fazer estão no log do servidor."), corpo);
			nota.AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled;
			nota.AddThemeFontSizeOverride("font_size", 11);
		}
		if (cli.Contas.Count == 0 && cli.ContasIlegiveis.Count == 0)
		{
			Nota(_pediContas ? "sem contas pra mostrar." : "pedindo a lista ao servidor...", corpo);
			// UMA VEZ SO, e nao a cada remontagem. Se o servidor devolvesse uma lista VAZIA (um
			// servidor sem armazenamento em disco, por exemplo), pedir dentro do desenho viraria
			// um pedido a cada pacote de ficha -- cinco varreduras da pasta de contas por segundo,
			// pra sempre. O botao "atualizar lista" continua sendo a saida manual.
			if (!_pediContas) { _pediContas = true; cli.SendVerbo("admin_contas"); }
		}
		else
		{
			foreach (GameClient.ContaInfo a in cli.Contas)
			{
				var h = new HBoxContainer();
				h.AddThemeConstantOverride("separation", 6);

				// (2026-10-22) A CONTA E OS PERSONAGENS SAO NOMES, e nome nao se traduz: o rotulo fica fora da traducao do Godot e
				// so as etiquetas passam pelo `Idioma` (com o jogo em ingles, uma conta chamada "bancada" continua "bancada")
				var nome = new Label
				{
					Text = (a.Online ? "● " : "○ ") + a.Conta
						 + (a.Admin ? "   [admin]" : "") + (a.Banida ? Idioma.T("   [banida]") : "")
						 + (a.ClasseRara ? Idioma.T("   [classe rara no próximo]") : ""),
					SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
					VerticalAlignment = VerticalAlignment.Center,
					TooltipText = a.Personagens.Length > 0 ? a.Personagens : Idioma.T("sem personagens"),
					AutoTranslateMode = Node.AutoTranslateModeEnum.Disabled,
				};
				nome.AddThemeColorOverride("font_color",
					a.Banida ? Tema.Perigo : a.Admin ? Tema.Destaque : Tema.Texto);
				nome.AddThemeFontSizeOverride("font_size", 13);
				h.AddChild(nome);

				string conta = a.Conta;
				bool eraAdmin = a.Admin, eraBanida = a.Banida;

				var bAdm = new Button
				{
					Text = eraAdmin ? "rebaixar" : "promover",
					TooltipText = eraAdmin
						? "tira o admin desta conta (o `AdminDemote` do original)"
						: "da admin a esta conta -- vale pros tres personagens dela",
				};
				bAdm.Pressed += () => cli.SendVerbo(eraAdmin ? "admin_rebaixar" : "admin_promover", conta);
				h.AddChild(bAdm);

				var bBan = new Button
				{
					Text = eraBanida ? "perdoar" : "banir",
					Disabled = eraAdmin,   // rebaixe antes: o servidor recusaria de qualquer jeito
					TooltipText = eraAdmin ? "rebaixe antes de banir um administrador" : "o `Ban` do original",
				};
				bBan.Pressed += () => cli.SendVerbo(eraBanida ? "admin_perdoar" : "admin_banir", conta);
				h.AddChild(bBan);

				// (2026-10-16) A CLASSE MAIS RARA NO PROXIMO PERSONAGEM DESTA CONTA -- o mesmo botao concede e cancela (`admin_classe_rara`)
				bool tinhaRara = a.ClasseRara;
				var bRara = new Button
				{
					Text = tinhaRara ? "cancelar classe rara" : "classe rara",
					TooltipText = tinhaRara
						? "tira a garantia: o proximo personagem desta conta volta a sortear a classe"
						: "o PROXIMO personagem desta conta nasce com a classe mais rara da raca (no modo aleatorio, a raca sai so entre as que tem classe rara)",
				};
				bRara.Pressed += () => cli.SendVerbo("admin_classe_rara", conta);
				h.AddChild(bRara);

				corpo.AddChild(h);
				// OS PERSONAGENS DA CONTA, recuados e menores: sao dado da lista, nao explicacao.
				if (a.Personagens.Length > 0) Nota("      " + a.Personagens, corpo).AddThemeFontSizeOverride("font_size", 11);
			}
		}

		// PELO NOME, pra quem nao esta na lista (conta recem-criada, ou o nome de um PERSONAGEM,
		// que e o que o admin ve andando na tela e nem sempre e igual ao da conta).
		var porNome = new LineEdit
		{
			PlaceholderText = "conta ou nome de personagem",
			Text = _contaDigitada,
			MaxLength = 32,   // o mesmo teto que o `Login` do servidor aplica ao nome da conta
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		porNome.TextChanged += t => _contaDigitada = t;

		var linhaNome = new HBoxContainer();
		linhaNome.AddThemeConstantOverride("separation", 6);
		linhaNome.AddChild(porNome);
		foreach ((string rotulo, string cmd) in new[]
		{
			("promover", "admin_promover"), ("rebaixar", "admin_rebaixar"),
			("banir", "admin_banir"), ("perdoar", "admin_perdoar"), ("classe rara", "admin_classe_rara"),
		})
		{
			var b = new Button { Text = rotulo };
			string comando = cmd;
			b.Pressed += () =>
			{
				if (_contaDigitada.Trim().Length == 0) { Chat.Sistema("escreva a conta ou o personagem."); return; }
				cli.SendVerbo(comando, _contaDigitada.Trim());
			};
			linhaNome.AddChild(b);
		}
		corpo.AddChild(linhaNome);

		var atualizar = new Button { Text = "atualizar lista", Alignment = HorizontalAlignment.Left };
		atualizar.Pressed += () => cli.SendVerbo("admin_contas");
		corpo.AddChild(atualizar);
	}

	/// <summary>
	/// OS DESTRUIDOS DA LISTA DE MORTOS, em ordem de nome. SO OS DESTRUIDOS: quem ainda esta morrendo nao
	/// se "restaura" -- isso e o Abort Planet Death, que tambem desfaz o ceu da explosao --, e o servidor
	/// recusaria de qualquer jeito.
	///
	/// Estatica e publica: e a regra do cartao sem o cartao, e a bancada pergunta por ela.
	/// </summary>
	public static List<Jandirus.Core.World.EstadoDaMorte> PlanetasDestruidos(Jandirus.Core.World.RegistroDeMortos mortos) =>
		[.. mortos.Todos
			.Where(e => Jandirus.Core.World.MortePlanetaria.EstaMorto(e.Fase))
			.OrderBy(e => e.Nome, StringComparer.OrdinalIgnoreCase)
			.ThenBy(e => e.Chave, StringComparer.Ordinal)];

	/// <summary>
	/// OS PLANETAS DESTRUIDOS, cada um com o seu botao de restaurar. O dono (2026-10-10): *"queria q fosse
	/// possivel eu ver a lista de planetas destruidos e selecionar os q quero restaurar"*.
	///
	/// E o `input(usr, "Restaurar qual planeta?") in PlanetDisableList` do original (`Planets.dm:254-280`),
	/// sem travar a tela e SEM IR ATE LA: o verb "Restore Planet" age sobre o lugar em que o admin esta (ou
	/// o disco sob ele, no espaco), e planeta morto recusa pouso. A lista ja estava no cliente -- o
	/// `S2C.Mortos` vai pra todo mundo, por causa da carta estelar --, entao este cartao nao pede nada ao
	/// servidor: ele desenha o que chegou e devolve a CHAVE do escolhido.
	/// </summary>
	/// <summary>
	/// (2026-10-18) AS SAGAS -- *"adicione um verb pra adm q permite ele resetar uma saga, pra eu poder resetar a do freeza de namek ja q ele morreu
	/// antes da hora"*. A lista vem do servidor (o cliente nao le o `npcs.json`): o botao pergunta (`admin_sagas`) e a resposta chega pelas
	/// escolhas (`S2C.Escolhas`, "id|nome -- estado"), uma linha por saga com o botao de resetar (`admin_saga_resetar id`). Ver
	/// `GameServer.SagaAdmin.cs`.
	///
	/// (2026-10-18) E O "CHEGAR AGORA" ao lado (`admin_saga_agora id`): o pedido do dono de o admin pular os dias de aviso do chefe e ele nascer
	/// agora. Mesmo metadado do Resetar, pra a bancada achar o botao DESTA saga.
	///
	/// (2026-10-20) E O "PULAR" (`admin_saga_pular id`): *"adicione um botao q pula uma saga ja matando o boss, pq sem querer resetei todas as
	/// sagas do server"* -- a saga fecha vencida, com os chefes dela mortos. Ver `GameServer.AdminPularSaga`.
	///
	/// (2026-10-20) E O RESETAR E O PULAR PEDEM DOIS CLIQUES (*"ponha confirmação nos botões Pular e Resetar das sagas (o primeiro clique pede
	/// confirmação, o segundo faz)"*) -- ver <see cref="BotaoDaSagaQueConfirma"/>. O "Chegar agora" segue de um clique.
	/// </summary>
	private void PainelDasSagas(GameClient cli)
	{
		VBoxContainer corpo = Cartao("Sagas");
		Nota("Resetar tira os chefes da saga do mundo e confere o marco de novo: se alguém já passou dele, ela recomeça do começo, na vez dela; se "
		   + "ninguém passou, ela dorme até alguém passar. Chegar agora pula os dias de aviso: os chefes a caminho chegam já (a saga que não começou "
		   + "dispara do marco e chega na hora). Pular fecha a saga VENCIDA, com os chefes dela mortos (ninguém vira herói, e quem joga não ouve "
		   + "anúncio). As outras sagas ficam como estão. Resetar e Pular pedem dois cliques: o primeiro pede a confirmação, o segundo faz.", corpo);
		var pedir = new Button { Text = "Ver as sagas", TooltipText = "pergunta ao servidor o estado de cada saga da cadeia" };
		pedir.Pressed += () => cli.SendVerbo("admin_sagas", "");
		corpo.AddChild(pedir);
		if (cli.Escolhas is not { Verbo: "admin_sagas" } lista) return;

		foreach (string item in lista.Itens)
		{
			string[] partes = item.Split('|', 2);
			string id = partes[0];
			var h = new HBoxContainer();
			h.AddThemeConstantOverride("separation", 6);
			var rotulo = new Label
			{
				Text = partes.Length > 1 ? partes[1] : item,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			};
			h.AddChild(rotulo);
			Button b = BotaoDaSagaQueConfirma("Resetar", "Confirmar o reset?", "admin_saga_resetar", id, $"tira os chefes e confere o marco da saga \"{id}\"");
			// A CHAVE VAI EM METADADO, como a do planeta: a bancada acha o botao DESTA saga por ela.
			b.SetMeta("resetar_saga", id);
			h.AddChild(b);
			var agora = new Button { Text = "Chegar agora", TooltipText = $"pula os dias de aviso da saga \"{id}\": os chefes a caminho chegam já" };
			agora.SetMeta("agora_saga", id);
			agora.Pressed += () =>
			{
				cli.SendVerbo("admin_saga_agora", id);
				cli.SendVerbo("admin_sagas", "");   // a lista volta com o estado novo
			};
			h.AddChild(agora);
			Button pular = BotaoDaSagaQueConfirma("Pular", "Confirmar o pular?", "admin_saga_pular", id,
												  $"fecha a saga \"{id}\" VENCIDA, com os chefes dela mortos (ninguém vira herói)");
			pular.SetMeta("pular_saga", id);
			h.AddChild(pular);
			corpo.AddChild(h);
		}
	}

	/// <summary>
	/// (2026-10-20) UM BOTAO DE SAGA DE DOIS CLIQUES (o Resetar, o Pular) -- o dono: *"ponha confirmação nos botões Pular e Resetar das sagas (o
	/// primeiro clique pede confirmação, o segundo faz)"*; o "sem querer resetei todas as sagas do server" foi um clique so em cada uma. E o
	/// botao de dois cliques da aba dos alunos (`BotaoDeConfirmar`): o primeiro ARMA (o texto vira a confirmacao, na cor de perigo), o segundo --
	/// em ate quatro segundos -- manda o verbo e pede a lista de novo; sem ele, o botao desarma sozinho (a assinatura da aba leva o armado). A
	/// chave e o verbo com a saga, entao armar um botao desarma os outros. Na letra dos outros botoes do cartao.
	/// </summary>
	private Button BotaoDaSagaQueConfirma(string rotulo, string confirmacao, string verbo, string id, string dica)
	{
		void Fazer()
		{
			GameClient.Instance?.SendVerbo(verbo, id);
			GameClient.Instance?.SendVerbo("admin_sagas", "");   // a lista volta com o estado novo
		}
		if (SagaDeUmCliqueDeTeste)
		{
			var direto = new Button { Text = rotulo, TooltipText = dica };
			direto.Pressed += Fazer;
			return direto;
		}
		Button b = BotaoDeConfirmar(rotulo, confirmacao, $"{verbo}:{id}", verbo, dica + " -- dois cliques: o primeiro pede a confirmação", Fazer);
		b.RemoveThemeFontSizeOverride("font_size");
		return b;
	}

	/// <summary>DEFEITO INJETADO (o robo `--diagtorneiocell`, capitulo P): o Resetar e o Pular de um clique so -- o jogo de antes.</summary>
	internal static bool SagaDeUmCliqueDeTeste;

	private void PainelDosPlanetasDestruidos(GameClient cli)
	{
		List<Jandirus.Core.World.EstadoDaMorte> destruidos = PlanetasDestruidos(cli.Mortos);
		VBoxContainer corpo = Cartao("Planetas destruídos", destaque: destruidos.Count > 0);
		if (destruidos.Count == 0)
		{
			Nota("Nenhum planeta destruído agora. Quando um morrer, ele aparece aqui com o botão de "
			   + "restaurar -- de onde você estiver.", corpo);
			return;
		}
		Nota($"{destruidos.Count} na lista de mortos. Restaurar funciona de onde você estiver, sem ir até a órbita: "
		   + "o planeta volta a aceitar pouso, e o povo volta na próxima manutenção.", corpo);

		foreach (Jandirus.Core.World.EstadoDaMorte e in destruidos)
		{
			var h = new HBoxContainer();
			h.AddThemeConstantOverride("separation", 6);

			// O GERADO LEVA A MARCA, e a chave vai na dica: dois mundos gerados podem ter o MESMO nome (o
			// que os separa e a seed), e duas linhas iguais nao diriam qual e qual.
			bool gerado = e.Chave.StartsWith('#');
			var nome = new Label
			{
				Text = gerado ? $"{e.Nome}   [gerado]" : e.Nome,
				SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
				VerticalAlignment = VerticalAlignment.Center,
				TooltipText = gerado ? $"mundo gerado, seed {e.Chave[1..]}" : "planeta do mapa",
				MouseFilter = Control.MouseFilterEnum.Stop,
			};
			nome.AddThemeColorOverride("font_color", Tema.Texto);
			nome.AddThemeFontSizeOverride("font_size", 13);
			h.AddChild(nome);

			string chave = e.Chave;
			var b = new Button
			{
				Text = "restaurar",
				TooltipText = $"o `Restaurar_Planeta` do original: {e.Nome} volta a existir",
			};
			// A CHAVE VAI EM METADADO: o texto e o mesmo em todas as linhas, e a bancada acha o botao
			// DESTE planeta por ela.
			b.SetMeta("restaurar_planeta", chave);
			b.Pressed += () => cli.SendVerbo("admin_restaurar_planeta", chave);
			h.AddChild(b);

			corpo.AddChild(h);
		}
	}

	/// <summary>
	/// O QUE PRECISA DE ALVO E DE TEXTO. Sao os quatro verbs do original que abriam um `input()`
	/// DEPOIS de escolher o mob: `Give (Skill)`, `Take_Skill`, `Give (Rank)` e `cmd_admin_pm`. O alvo
	/// vem do duplo clique; o texto, daqui. O cartao ACENDE (borda laranja) quando ha alguem marcado:
	/// e o que muda de estado nesta aba, e e o que se quer achar de relance.
	/// </summary>
	private void PainelDoAlvo(GameClient cli)
	{
		bool temAlvo = cli.AlvoId != 0;
		VBoxContainer corpo = Cartao("Sobre o alvo marcado", destaque: temAlvo);
		// A NOTA JUNTA O QUE ERAM DOIS AVISOS (o deste painel e o do fim da lista de verbs): os verbs
		// com "Target" e os botoes daqui agem sobre a MESMA pessoa, entao a explicacao e uma so.
		Nota(temAlvo
			? "O alvo está marcado: os verbs com \"Target\" e os botões abaixo agem sobre ele. Escreva "
			  + "o nome da skill, a chave do cargo, ou a mensagem."
			: "Marque alguém com DUPLO CLIQUE: os verbs com \"Target\" e os botões abaixo agem sobre ele. "
			  + "Sem marca (ou com a marca em você), os verbs com \"Target\" abrem a lista de quem está online. "
			  + "A permissão é conferida de novo no servidor -- esconder botão nunca foi permissão.", corpo);

		var noAlvo = new LineEdit
		{
			PlaceholderText = "nome da skill / chave do cargo / mensagem",
			Text = _textoDoAlvo,
			// menos o "<id>|" que vai na frente, com folga pra um id de cinco digitos
			MaxLength = Protocol.MaxArgDeVerbo - 8,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};
		noAlvo.TextChanged += t => _textoDoAlvo = t;
		corpo.AddChild(noAlvo);

		// OS BOTOES EMBAIXO DO CAMPO, numa fileira que quebra: ao lado dele, cinco botoes deixavam o
		// campo com um terco da largura e o placeholder cortado no meio.
		var botoes = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		botoes.AddThemeConstantOverride("h_separation", 6);
		botoes.AddThemeConstantOverride("v_separation", 4);
		foreach ((string rotulo, string cmd, string dica) in new[]
		{
			("dar skill", "admin_skill_dar", "o `Give (Skill)` do original: por nome ou typepath"),
			("tirar skill", "admin_skill_tirar", "o `Take_Skill`: desfaz um presente errado"),
			("dar cargo", "admin_cargo_dar", "o `Give (Rank)`: poe no trono ignorando os requisitos"),
			// DESTITUIR NAO OLHA O ALVO: destitui-se um TRONO pela chave escrita ao lado, e o dono
			// dele costuma estar offline -- que e o motivo mais comum de precisar disto. O botao mora
			// nesta fileira porque e aqui que existe o campo de texto.
			("tirar cargo", "admin_cargo_tirar", "esvazia o trono da chave escrita acima (o alvo marcado e ignorado)"),
			("PM", "admin_pm", "mensagem particular. Os outros admins recebem copia"),
		})
		{
			var b = new Button { Text = rotulo, Disabled = !temAlvo, TooltipText = dica };
			string comando = cmd;
			b.Pressed += () =>
			{
				if (_textoDoAlvo.Trim().Length == 0) { Chat.Sistema("escreva o texto antes."); return; }
				// "alvoId|texto" -- o canal de verbs carrega UM argumento so, e este e o formato que
				// o resto do painel ja usa (ver `admin_marco`).
				cli.SendVerbo(comando, $"{cli.AlvoId}|{_textoDoAlvo.Trim()}");
			};
			botoes.AddChild(b);
		}
		corpo.AddChild(botoes);
	}

	/// <summary>
	/// A LIMPEZA TOTAL DO SERVIDOR -- o pedido do dono: *"um verb pra adm no menu P q LIMPA O SERVER
	/// TODO... dando uma limpa total como se tivesse acabado de rodar pela primeira vez"*.
	///
	/// ============================ UM CLIQUE NAO PODE BASTAR, E AQUI SAO DOIS PASSOS ============================
	/// Isto apaga contas, personagens, construcoes, veiculos, dominios, tronos, discipulados e sagas --
	/// e nao volta. A confirmacao tem que ser dificil de dar POR ACIDENTE (e nao dificil de dar):
	///
	///   1. "Preparar limpeza" nao apaga nada. Ele pede ao servidor o INVENTARIO -- quantas contas,
	///      quantas obras, quantos planetas dominados, quantos jogadores online -- e um codigo de
	///      quatro caracteres sorteado na hora, que vale por um minuto.
	///   2. So depois de LER a lista e DIGITAR esse codigo o segundo botao acende.
	///
	/// O codigo e sorteado no servidor e nunca existiu antes desta tela: nao da pra decorar, nao da
	/// pra colar de um comando de ontem, e um painel esquecido aberto vence sozinho. E como a lista
	/// e recontada a cada previa, quem confirma esta confirmando o numero que esta vendo.
	///
	/// A PERMISSAO NAO ESTA AQUI. Este painel so aparece pra quem tem a aba, e a aba e escondida de
	/// quem nao e admin -- mas os dois verbs sao conferidos de novo no servidor, pelo mesmo funil de
	/// admin de todos os outros. Esconder botao nunca foi permissao.
	/// ========================================================================================================
	/// </summary>
	private void PainelDePerigo(GameClient cli)
	{
		VBoxContainer corpo = CartaoDaZonaDePerigo("ZONA DE PERIGO");

		GameClient.PreviaDeLimpeza p = cli.Limpeza;

		if (p.Codigo.Length == 0)
		{
			Nota("Limpar o servidor apaga TUDO o que foi jogado aqui -- contas e personagens, construções "
				+ "e veículos, planetas dominados, cargos, discipulados e o andamento das sagas -- e não há "
				+ "como desfazer. O botão abaixo NÃO apaga nada: ele só mostra a lista do que sumiria, com "
				+ "contagem.", corpo);

			// (2026-12-11, o pedido 369) O PROXIMO MUNDO, antes do botao: o que esta limpeza vai fazer com o mundo novo
			PainelDoProximoMundo(cli, corpo);

			var preparar = new Button
			{
				Text = "Preparar limpeza total do servidor...",
				Alignment = HorizontalAlignment.Left,
				TooltipText = "passo 1 de 2: pede ao servidor o inventario do que existe hoje. "
							+ "Nada e apagado por este botao",
			};
			preparar.AddThemeColorOverride("font_color", Tema.Perigo);
			preparar.Pressed += () => cli.SendVerbo("admin_limpar");
			corpo.AddChild(preparar);
			return;
		}

		// ---------------------------------------------------------- a previa chegou
		corpo.AddChild(Titulo("ISTO VAI SUMIR PARA SEMPRE:", Tema.Perigo));

		// UMA LINHA POR SISTEMA, com o numero na frente. E o que o dono pediu em voz alta: "quem
		// confirma tem que saber o tamanho do que esta fazendo" -- e tamanho e numero, nao adjetivo.
		foreach (string l in p.Linhas)
		{
			var item = new Label { Text = "   " + l, AutowrapMode = TextServer.AutowrapMode.WordSmart };
			item.AddThemeColorOverride("font_color", Tema.Texto);
			item.AddThemeFontSizeOverride("font_size", 13);
			corpo.AddChild(item);
		}

		Nota($"Para confirmar, digite o código abaixo. Ele vale por {p.Segundos} segundos e não "
			+ "serve pra mais nada depois disso.", corpo);

		var codigo = new Label
		{
			Text = p.Codigo,
			HorizontalAlignment = HorizontalAlignment.Center,
		};
		codigo.AddThemeColorOverride("font_color", Tema.Perigo);
		codigo.AddThemeFontSizeOverride("font_size", 28);
		corpo.AddChild(codigo);

		var campo = new LineEdit
		{
			PlaceholderText = "digite o codigo acima",
			Text = _codigoDaLimpeza,
			MaxLength = 16,
			Alignment = HorizontalAlignment.Center,
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
		};

		var confirmar = new Button
		{
			Text = "APAGAR O SERVIDOR",
			// COMECA DESLIGADO e so acende com o codigo certo digitado. Nao e a guarda de verdade
			// (o servidor confere de novo, e e la que a decisao vale) -- e o que impede o clique
			// reflexo de quem nem leu a lista.
			Disabled = !string.Equals(_codigoDaLimpeza.Trim(), p.Codigo, StringComparison.OrdinalIgnoreCase),
			TooltipText = "passo 2 de 2: derruba todo mundo SEM salvar e apaga a pasta de saves",
		};
		confirmar.AddThemeColorOverride("font_color", Tema.Perigo);

		// O BOTAO SO LIGA/DESLIGA, e a pagina NAO se remonta a cada tecla: remontar recriaria a
		// `LineEdit` (e o foco, e o cursor) no meio da digitacao. Por isso o `TextChanged` mexe no
		// `Disabled` do botao na mao em vez de chamar `Redesenhar`.
		campo.TextChanged += t =>
		{
			_codigoDaLimpeza = t;
			confirmar.Disabled = !string.Equals(t.Trim(), p.Codigo, StringComparison.OrdinalIgnoreCase);
		};

		void Apagar()
		{
			if (confirmar.Disabled) return;
			cli.SendVerbo("admin_limpar_ja", _codigoDaLimpeza.Trim());
			_codigoDaLimpeza = "";
		}
		campo.TextSubmitted += _ => Apagar();
		confirmar.Pressed += Apagar;

		var linha = new HBoxContainer();
		linha.AddThemeConstantOverride("separation", 6);
		linha.AddChild(campo);
		linha.AddChild(confirmar);
		corpo.AddChild(linha);

		var desistir = new Button { Text = "cancelar", Alignment = HorizontalAlignment.Left };
		// CANCELAR E PEDIR A PREVIA DE NOVO? Nao: e so esquecer o codigo daqui. O do servidor vence
		// sozinho em um minuto, e um verb novo pra "cancelar" seria um caminho a mais pra manter --
		// com o unico efeito de encurtar um prazo que ja e curto.
		desistir.Pressed += () => { _codigoDaLimpeza = ""; cli.EsquecerLimpeza(); };
		corpo.AddChild(desistir);
	}

	/// <summary>
	/// O CARTAO DA ZONA DE PERIGO: a peca <see cref="Cartao"/> com a borda e o titulo em
	/// <see cref="Tema.Perigo"/>. A peca comum so sabe a borda laranja de destaque -- e laranja e a
	/// cor do que se olha PRIMEIRO, o oposto do que este cartao pede. O metadado `perigo` e o que a
	/// bancada le pra saber que o ultimo cartao da aba e este.
	///
	/// Mora aqui como helper privado por regra da frente (MenuJogo.Pecas.cs e compartilhado);
	/// deveria subir pra la como um `Cartao(..., cor:)`.
	/// </summary>
	private VBoxContainer CartaoDaZonaDePerigo(string titulo)
	{
		var card = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		card.AddThemeStyleboxOverride("panel", Tema.Caixa(Tema.PainelClaro, Tema.Perigo, 10));
		card.SetMeta("cartao", "secao");
		card.SetMeta("titulo", titulo);
		card.SetMeta("perigo", true);

		var corpo = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		corpo.AddThemeConstantOverride("separation", 4);
		Label t = Tema.Rotulo(titulo);
		t.AddThemeColorOverride("font_color", Tema.Perigo);
		corpo.AddChild(t);
		card.AddChild(corpo);
		_conteudo.AddChild(card);
		return corpo;
	}

	/// <summary>
	/// O PEDACO DESTA ABA NA ASSINATURA DE CACHE (ver `MenuJogo.Assinatura`): tudo que ESTA aba
	/// desenha e que a assinatura basica (em MenuJogo.cs) nao cobre entra aqui, nos mesmos
	/// arredondamentos em que e desenhado. Vazio = a basica basta: ela ja leva o alvo (que acende o
	/// cartao e os botoes), a forma atual, o clima, o codigo da limpeza e as contas.
	/// </summary>
	// O PEDIDO DE ALVO E A LISTA DE ONLINE ENTRAM NA ASSINATURA: sem isto o cartao de escolha nao aparecia (o
	// resto da ficha nao mudou) e a lista chegava do servidor sem redesenhar.
	//
	// E OS PLANETAS DESTRUIDOS TAMBEM, pela mesma razao: o `S2C.Mortos` chega sem mexer em mais nada desta
	// assinatura, e o cartao continuaria oferecendo um planeta que ja voltou (ou nao mostraria o que morreu).
	//
	// (v0.3.0) E O MODO DAS RACAS, pela mesma razao outra vez: o `S2C.ModoDeRacas` chega sem mexer em mais nada, e o cartao
	// ficava em "perguntando ao servidor..." pra sempre -- a `--diagv030` (RA) pegou o cartao sem botao nenhum.
	private string ExtraDaAssinaturaDeAdmin(SheetState f) =>
		$"{_alvoPedido?.Cmd ?? ""}|{string.Join(",", (GameClient.Instance?.Online ?? []).Select(o => o.Id))}"
		+ $"|{(GameClient.Instance is { } c ? string.Join(",", PlanetasDestruidos(c.Mortos).Select(e => e.Chave)) : "")}"
		+ $"|{GameClient.Instance?.ModoDeRacas}"
		// (2026-11-01, o pedido 213) E OS CUSTOS DO OUTRO MUNDO, pela mesma razao: o `S2C.CustosDoAlem` chega sem mexer em mais nada.
		+ $"|{Jandirus.Core.World.CustosDoAlem.Resumo()}"
		// (2026-10-18) E A LISTA DAS SAGAS, pela mesma razao: ela chega pelas escolhas sem mexer em mais nada desta assinatura.
		+ $"|{(GameClient.Instance?.Escolhas is { Verbo: "admin_sagas" } sagas ? sagas.ChegouEm : 0)}"
		// (2026-12-06, o pedido 300) E A RESPOSTA DOS GANHOS ATE A DERROTA DO VEGETA, pela mesma razao: ela chega pelas escolhas -- cada uma
		// que chega (`AoEscolhasDoGanhoDaSaga`), e nao a que esta na lista agora: a das sagas pode ja ter tomado o lugar dela.
		+ $"|{_ganhoDaSagaVez}"
		// (2026-12-08, o pedido 323) E A RESPOSTA DO BP INICIAL DE RACA E CLASSE, pela mesma razao.
		+ $"|{_bpInicialVez}"
		// (2026-12-11, o pedido 369) E AS ESCOLHAS DO PROXIMO MUNDO, pela mesma razao.
		+ $"|{_proximoMundoVez}"
		// (2026-10-20) E O BOTAO DE SAGA ARMADO (o Resetar e o Pular de dois cliques): sem isto ele seguiria dizendo "Confirmar" depois de desarmar.
		+ $"|{(Time.GetTicksMsec() < _gestoArmadoAteMs ? _gestoArmado : "")}"
		// (2026-11-24, o pedido 246) E OS ARQUIVOS DE CONTA QUE NAO ABREM, pela mesma razao: a lista deles chega no `S2C.Contas` sem
		// as contas mudarem, e o cartao nao desenharia o arquivo marcado (nem o tiraria depois de consertado).
		+ $"|{string.Join(",", (GameClient.Instance?.ContasIlegiveis ?? []).Select(i => $"{i.Arquivo}{i.Online}"))}";
}
