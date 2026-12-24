using Godot;
using Jandirus.Core.Magic;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// **A TABELA DE DESEJOS EM JOGO** -- o que o Shenron (e o Porunga) fazem. Porte de
/// `Code/Modules/Magic/WishTable.dm`.
///
/// ============================ QUANTOS COUBERAM, E QUANTOS NAO ============================
/// Vinte entradas na tabela (`Core/Magic/Desejos.cs`), das quais uma e "Cancelar" e nao e desejo.
/// **Quinze desejos portados, quatro nao portados** -- e os quatro APARECEM na lista, dizem por que
/// nao vieram e **nao consomem pedido**. E o caminho que o port ja usa pras tecnicas
/// (<see cref="Jandirus.Core.Skills.Modo.NaoPortada"/>): o jogador le "ainda nao foi portado" em vez
/// de apertar um botao que mente.
///
/// OS QUATRO, com o motivo curto (o longo esta em cada `DesejoDef.Falta`):
///   * **Calcinha** -- a arte nao foi importada, e o item existe pra ser vestido;
///   * **Dar uma alma** -- `HasSoul` so e lido pelos rituais dimensionais, e magia nao foi portada;
///   * **Ganhar magia** -- morto no PROPRIO DM (o menu diz "Gain Magic", o `switch` so conhece "Give
///     Magic": consumia o pedido e nao fazia nada) e nao ha magia aqui;
///   * **Imortalidade** -- nao ha flag de imortal, e ela teria que ser lida pela morte, pelo
///     envelhecimento e pelo sol.
///
/// A vigesima-primeira entrada do arquivo do DM, "Gender Change" (:383-408), **nao esta na tabela**:
/// o codigo dela existe la e a string nunca entra no menu. E codigo morto no original.
/// ======================================================================================
///
/// ============================ OS CINCO DEFEITOS DO ORIGINAL, DECIDIDOS UM A UM ============================
///   1. **"Kill Somebody" NUNCA MATA** (:310-326): os dois ramos do `if` imprimem a mesma frase e
///      nenhum encosta no alvo. Alem disso a comparacao esta INVERTIDA em relacao ao proprio texto do
///      prompt (*"If their power exceeds the creators power, it won't work!"*), e o `TrueWishPower` que
///      chega la e o `WishPower` CRU (a chamada de :170 passa o bruto). **Decisao: portar a INTENCAO** --
///      mata quem for mais FRACO que o poder do set, falha contra quem for mais forte. Deixar o botao
///      la sem matar seria um botao que mente, e tirar seria esconder um desejo que o dono pediu.
///   2. **"Gain Magic" x "Give Magic"** (:137 vs :473) -- nomes diferentes, desejo morto. Ver acima.
///   3. **O menu DUPLICA** a cada pedido da mesma invocacao (`WishList` declarada fora do `while`,
///      :118). Aqui o menu e funcao pura e nasce novo.
///   4. **`WishCount += GenerateWishList(usr)`** soma `null` (`Dragonballs.dm:229`). Aqui quem conta e
///      o `ContarUmDesejo`, chamado de um lugar so.
///   5. **O `WishPower` que cresce e some**: `WishPower *= max(nl[1],1)` (:172) escreve na ESFERA, e a
///      invocacao seguinte re-copia o valor DA ESTATUA (`Dragonballs.dm:196`). Intencao escrita,
///      resultado zero -- em ambos os sentidos, porque o `TrueWishPower` ja foi calculado antes do
///      laco. Aqui o set **e** a estatua, entao o crescimento fica. E a unica leitura em que "desperdicar
///      o pedido deixa as esferas mais fortes" quer dizer alguma coisa.
/// ======================================================================================================
///
/// ============================ E A LINGUA DOS DEUSES **NAO** ENTRA AQUI ============================
/// Grep da Fase 0, reconferido: `godtongue` nao aparece uma unica vez em `Dragonballs.dm`. Ela e
/// portao EXCLUSIVO do Super Shenron (`ProceduralSpace.dm:1587`). Poe-la neste caminho seria inventar
/// uma regra que o original nao tem -- e fecharia o Shenron pra 22 das 24 racas.
/// ==========================================================================================
/// </summary>
public sealed partial class GameServer
{
	/// <summary>O que os desejos disseram -- ligada so pela bancada, como a <see cref="EscutaDasEsferas"/>.</summary>
	internal static List<string>? EscutaDosDesejos;

	/// <summary>
	/// QUEM UM DESEJO PODE ALCANCAR -- **`EhPessoa`, e nao `EhJogador`**.
	///
	/// ============================ A DIFERENCA E MEDIDA, E ELA E A CERTA ============================
	/// `EhJogador` exige **dono na tela** (`Peer != null`), e serve pras contas do mundo (lotacao de
	/// planeta, marcos de saga) -- contar um corpo sem dono ali seria contar duas vezes. Aqui a
	/// pergunta e outra: *"isto e uma pessoa, com identidade propria?"*. `EhPessoa` responde a essa, e
	/// e a mesma que o `Restore_Youth` do lote G8 ja faz sobre o alvo dele, pelo mesmo motivo.
	///
	/// O DM pergunta `M.client` (dono na tela) em quatro desejos e **`for(var/mob/M)` cru** nos dois de
	/// revive -- ou seja, la o revive alcanca ate NPC. `EhPessoa` fica no meio: alcanca quem tem
	/// identidade e nao alcanca corpo do mundo. Ressuscitar o chefe de uma saga com um desejo seria
	/// desfazer a saga.
	///
	/// E ELA E O QUE FAZ A BANCADA MEDIR O CAMINHO DE VERDADE: um corpo forjado tem conta e assinatura
	/// e **nao** tem `Peer`. Com `EhJogador`, toda prova de alvo desta fase teria que forjar um
	/// segundo caminho -- e mediria o caminho forjado.
	/// ==========================================================================================
	/// </summary>
	private IEnumerable<ServerPlayer> Pessoas => _players.Values.Where(EhPessoa);

	// =====================================================================
	// O MENU
	// =====================================================================
	/// <summary>
	/// **O DRAGAO SUBIU: A JANELA DE DESEJOS ABRE** pra quem o invocou. Chamado pelo `InvocarODragao` assim
	/// que o dragao sobe, e pelo `db_desejar` sem argumento.
	///
	/// ERA UMA LISTA NO CHAT -- uma linha por desejo, com o id entre colchetes -- e uma caixa de texto na aba
	/// World pra devolver o id. O dono (2026-10-10): *"deveria aparecer um menu com varios desejos q vc pode
	/// escolher e caso tenha um target o jogo vai perguntar se e pra vc ou pra outra pessoa q vc pode escolher
	/// e nao ter q abrir um menu e colocar um id de pedido"*. A lista, o motivo de cada desejo apagado e quem
	/// cada um alcanca viajam no `S2C.MenuDoDragao`: ver `GameServer.MenuDoDragao.cs`, que e tambem quem le o
	/// <see cref="DesejoDef.Alvo"/> de cada linha (o campo que diz o que a segunda etapa pergunta).
	///
	/// O CONTRATO DA FASE 1 CONTINUA O MESMO: a entrada e `(pl, s)`, o gate de poder sai de `s`, e quem concede
	/// chama <see cref="ContarUmDesejo"/>.
	/// </summary>
	private void AbrirOsDesejos(ServerPlayer pl, SetDeEsferas s)
	{
		Avisar(pl, $"{s.NomeDoDragao} aguarda. Pedidos nesta ativação: "
				 + $"{s.Desejos - s.Pedidos} de {s.Desejos}.");
		if (!DragaoSobeSemJanelaDeTeste) MandarOMenuDoDragao(pl, abrir: true);
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--menudodragaoteste`): o dragao sobe e a janela de desejos de quem o invocou
	/// nao abre -- o que este port fez ate 2026-10-10, quando a lista ia pro chat. Falso em jogo, sempre.
	/// </summary>
	internal bool DragaoSobeSemJanelaDeTeste;

	/// <summary>
	/// A LISTA QUE ESTE JOGADOR VE. So costura os cinco fatos e chama a funcao pura do Core -- a escada
	/// nao tem uma segunda copia aqui dentro.
	/// </summary>
	/// <summary>
	/// (2026-10-21) O FATOR DOS NUMEROS DESTE DRAGAO: 1 no Porunga ancestral, os 5 das Black Star (`FatorNegro`), e os 20 do Super Shenlong
	/// -- 4 x a Black Star em tudo (dono: *"super shenlong seria 4 vezes o poder da black star em tudo, menos no potencial"*).
	///
	/// (2026-10-22) E NOS SETS DE JOGADOR, A FORCA DIVIDIDA: a forca do set se divide pelos pedidos -- 1 pedido = 100%, 2 = 50% cada, 3 = 33%
	/// cada (`ConfigDaEstatua.ForcaDeCadaPedido`). O dono pediu o menu de criacao com *"a quantidade, a força etc"* e escolheu esta troca: o
	/// Shenlong de um pedido forte, o dragao de tres pedidos fracos. Vale pros sets que ja existiam.
	/// </summary>
	internal double FatorDoDragao(SetDeEsferas s) =>
		s.Id == Desejos.IdDoSetDoSuper ? (SuperSemMultiplicadorDeTeste ? 1 : Desejos.MultiplicadorDoSuper)
		// (2026-10-31, o pedido 195) EhSetDeJogador, e nao o id: a copia por jogador de um set de jogador divide a forca como o set dela.
		: EhSetDeJogador(s) ? (ForcaInteiraDeTeste ? 1 : ConfigDaEstatua.ForcaDeCadaPedido(s.Desejos))
		: FatorNegro(s);

	/// <summary>
	/// (2026-10-22) DEFEITO INJETADO (`--desejoteste`, `--menudodragaoteste`, robo `--diagdesejos`): o set de jogador da a forca inteira em
	/// cada pedido, quantos houver -- o jogo de antes do menu da estatua. Falso em jogo, sempre.
	/// </summary>
	internal static bool ForcaInteiraDeTeste;

	/// <summary>(2026-10-22) A forca de UM pedido deste set: nos de jogador, a do set dividida pelos pedidos; nos outros, a do set.</summary>
	internal double PoderDeCadaPedido(SetDeEsferas s) => EhSetDeJogador(s) ? s.Poder * FatorDoDragao(s) : s.Poder;

	/// <summary>(2026-10-21) DEFEITO INJETADO (bancada `--desejoteste`): o Super com os numeros do Shenron. Falso em jogo, sempre.</summary>
	internal static bool SuperSemMultiplicadorDeTeste;

	/// <summary>(2026-10-21) Os marcos deste dragao: os 15 do Super, e nos outros os do Shenron vezes o fator (10 nas Black Star).</summary>
	internal int MarcosNoDragao(SetDeEsferas s) =>
		s.Id == Desejos.IdDoSetDoSuper ? Desejos.MarcosDoSuper : Desejos.MarcosDoFator(FatorDoDragao(s));

	private IEnumerable<DesejoDef> MenuDaqui(ServerPlayer pl, SetDeEsferas s) =>
		Desejos.Menu(s.Poder, s.Desejos,
			s.Id == EsferasNegras.IdDoSet ? BlackStarComSupremoDeTeste : s.TemSupremo,
			pl.Ficha.Genoma?.RacePercent("Saiyan") ?? 0)
		.Concat(DesejosTreino417(s))
		// (2026-10-23) OS PEDIDOS SO DAS BLACK STAR (a Danca da Fusao, dono): no fim da lista delas, e de nenhum outro dragao
		.Concat(s.Id == EsferasNegras.IdDoSet || DancaEmTodoDragaoDeTeste ? Desejos.DaBlackStar : [])
		// (2026-10-22) O QUE O CRIADOR DESLIGOU no menu da estatua nao esta no dragao dele -- nem na janela, nem no pedido por verbo (que
		// procura AQUI dentro)
		.Where(d => DesligadosIgnoradosDeTeste || !s.Desligados.Contains(d.Id));

	/// <summary>
	/// (2026-10-22) DEFEITO INJETADO (`--menudodragaoteste`, `--desejoteste`): o dragao ignora os desejos que o criador desligou -- o jogo de
	/// antes do menu da estatua. Falso em jogo, sempre.
	/// </summary>
	internal static bool DesligadosIgnoradosDeTeste;

	/// <summary>
	/// `kai_body_wish_ok(M)` (`WishTable.dm:55-56`) -- os TRES ao mesmo tempo: raca Kai, classe Golden
	/// Apple, **e** ser o Kaioshin de agora.
	///
	/// O terceiro e por CONTA e nao por assinatura, e nao e descuido: o livro de tronos deste port e
	/// por conta (ver `GameServer.Ranks.cs`), e comparar "assinatura contra conta" nunca casaria -- que
	/// e exatamente o defeito que a Fase 0 achou no set eterno do DM. Mesma escolha ja feita no portao
	/// do Guardiao da Terra, em `ErguerEstatua`.
	///
	/// (2026-12-07, o pedido 307) So o Super Shenron pergunta por ele: o corpo de Saiyajin saiu da tabela do Shenron comum.
	/// </summary>
	private bool EhKaioshinDoCorpo(ServerPlayer pl) =>
		string.Equals(pl.Race, "Kai", StringComparison.OrdinalIgnoreCase)
		&& string.Equals(pl.Class, "Golden Apple", StringComparison.OrdinalIgnoreCase)
		// (2026-10-16) POR VAGA: o Kaioshin tem cinco (`RankDef.Vagas`), e qualquer um deles e "o Kaioshin de agora"
		&& string.Equals(CargoDe(pl.Conta), "kaioshin", StringComparison.OrdinalIgnoreCase);

	// =====================================================================
	// O PEDIDO
	// =====================================================================
	/// <summary>
	/// **`db_desejar <id> [alvo]`** -- o `input("Make your wish.")` do DM (`WishTable.dm:150`).
	///
	/// ============================ O MODAL VIROU ARGUMENTO, COMO O RESTO DO PORT ============================
	/// O original abre ate seis caixas encadeadas por desejo (escolha, alvo, "summon them to you?",
	/// "make extremely young?"). Num servidor autoritativo nao ha caixa bloqueante -- e a escolha ja foi
	/// feita e escrita duas vezes neste sistema (a conquista e o `Redo` da estatua): **o que era caixa
	/// de dialogo virou ARGUMENTO**. Sem alvo, o verbo LISTA os alvos possiveis em vez de recusar.
	/// ==================================================================================================
	/// </summary>
	private void PedirDesejo(ServerPlayer pl, string arg)
	{
		// ============================ SO QUEM INVOCOU PEDE, E ISSO E O CONSERTO DO FURO MAIOR ============================
		// No DM a trava e por ESFERA (`obj/var/tmp/summoned`), entao sete pessoas clicando as sete
		// esferas diferentes abriam sete listas da MESMA ativacao -- `Wishs x 7` desejos, vinte e um no
		// Porunga. A Fase 1 ja mudou a trava pro SET; esta linha fecha a outra metade: a lista e de quem
		// esta diante do dragao, e nao de quem passa por perto.
		// ==========================================================================================================
		KeyValuePair<int, Invocacao> par = _invocacoes.FirstOrDefault(i => i.Value.Invocador == pl.Id);
		if (par.Value is not { } inv || SetPorId(inv.Set) is not { } s)
		{ Avisar(pl, "não há dragão nenhum diante de você. Reúna as sete e invoque."); return; }

		if (s.Pedidos >= s.Desejos)
		{ Avisar(pl, "este set já deu tudo o que tinha nesta ativação."); return; }

		string[] p = arg.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
		if (p.Length == 0) { AbrirOsDesejos(pl, s); return; }

		string alvo = p.Length > 1 ? p[1].Trim() : "";

		DesejoDef? d = MenuDaqui(pl, s).FirstOrDefault(
			x => string.Equals(x.Id, p[0], StringComparison.OrdinalIgnoreCase));

		if (d == null)
		{
			Avisar(pl, $"{s.NomeDoDragao} não conhece esse desejo. Escolha um da lista da janela de desejos.");
			return;
		}

		// "Cancel" (:156-158): sai SEM consumir. O `break` do original -- e ele encerra a invocacao
		// inteira, mesmo que sobrassem pedidos.
		if (d.Id == "cancelar")
		{
			FecharAInvocacao(s.Id, $"{pl.NomeVisto} desiste do pedido, e {s.NomeDoDragao} some no céu.");
			return;
		}

		// ============================ O NAO-PORTADO NAO COBRA ============================
		// Ele e uma recusa e nao um desejo: nada e consumido, o dragao continua de pe, e a frase diz o
		// motivo em vez de "falhou". Ver o cabecalho de `DesejoDef.Portado`.
		// ============================================================================
		if (!d.Portado)
		{
			Avisar(pl, $"{s.NomeDoDragao} escuta \"{d.Nome}\"... e o desejo ainda NÃO FOI PORTADO "
					 + "deste jogo. Nenhum pedido foi gasto.");
			Avisar(pl, $"  motivo: {d.Falta}");
			// O NOME NO `switch` DO ORIGINAL, e nao so a linha: e ele que faz o jogador (ou quem for
			// portar isto um dia) achar o desejo no `WishTable.dm` sem contar linha.
			Avisar(pl, $"  no original: \"{d.Dm}\" ({d.Linha})");
			return;
		}

		// ============================ O BLOQUEIO DO CRIADOR ============================
		// `if(E_G==originator.key)` (:199 e :207) -- **as esferas usam o poder de quem as criou, e esse
		// poder nao amplifica a si mesmo**. Vale pros DOIS desejos que dao poder: "Power" e o supremo.
		//
		// Por ASSINATURA, que e o que o DM grava na estatua (`CreatorSig`, :164-169) justamente pra
		// sobreviver ao relog. E no set ETERNO **ninguem e bloqueado**, porque nao ha criador -- que e
		// o mesmo resultado do original, ainda que la ele saia de um defeito (`blockid =
		// Earth_Guardian`, uma signature, comparada contra `usr.key`: nunca casa).
		// ==========================================================================
		if (OCriadorNaoPede(pl, s, d))
		{
			Avisar(pl, $"{s.NomeDoDragao}: \"as esferas usam o SEU poder -- ele não pode amplificar a si "
					 + "mesmo.\"");
			AnunciarDesejo($"O pedido de {pl.NomeVisto} falha: quem criou as esferas não se amplifica com elas.");
			// `return list(wishpower,TRUE)` -> `if(nl[2] == TRUE) break` (:173): a invocacao INTEIRA
			// encerra, mesmo que sobrassem pedidos. E o castigo do original, e ele fica.
			FecharAInvocacao(s.Id, $"{s.NomeDoDragao} se recolhe.");
			return;
		}

		if (!Conceder(pl, s, d, alvo)) return;   // recusa: nada consumido, o dragao continua de pe
		ContarUmDesejo(s);
	}

	/// <summary>
	/// ESTE PEDIDO E O DO CRIADOR SE AMPLIFICANDO? -- o bloqueio de cima, numa pergunta so. Quem pede
	/// (<see cref="PedirDesejo"/>) e o menu do dragao, que apaga a linha com o motivo ANTES de o jogador gastar
	/// a invocacao nela, perguntam aqui.
	/// </summary>
	private static bool OCriadorNaoPede(ServerPlayer pl, SetDeEsferas s, DesejoDef d) =>
		d.Id is "poder" or "supremo" or Terra417
		&& s.CriadorSig.Length > 0
		&& string.Equals(s.CriadorSig, pl.Assinatura, StringComparison.Ordinal);

	/// <summary>
	/// **O FUNIL DE TODOS OS EFEITOS.** Devolve `true` quando o desejo foi CONCEDIDO (e so entao ele e
	/// contado).
	///
	/// Um `switch` e nao um dicionario de delegates: e a mesma forma do `proc/Wish` do original, cada
	/// ramo carrega a linha do DM ao lado, e a leitura lado a lado com a fonte e o que faz uma revisao
	/// 1:1 ser possivel.
	/// </summary>
	private bool Conceder(ServerPlayer pl, SetDeEsferas s, DesejoDef d, string alvo)
	{
		// (2026-10-29, o pedido 168) O DESEJO DE SI MESMO PODE IR PRA UM CONHECIDO ONLINE -- ver `DesejosPraOutro`
		ServerPlayer quem = pl;
		if (DesejosPraOutro.Contains(d.Id))
		{
			if (QuemRecebe(pl, alvo) is not { } escolhido)
			{
				Avisar(pl, "essa pessoa não está online, ou você não a conhece. Nenhum pedido foi gasto.");
				return false;
			}
			quem = escolhido;
			// (2026-12-15, o pedido 401) Conferir quem recebe antes de anunciar o presente ou consumir o pedido.
			if (d.Id == "tecnologia" && RecusaDaTecnologia(quem) is { } motivo)
			{
				Avisar(pl, $"{motivo} Nenhum pedido foi gasto.");
				return false;
			}
			if (quem != pl) AnunciarDesejo($"{pl.NomeVisto} faz o pedido a {s.NomeDoDragao} para {quem.Name}!");
		}
		_presenteado = quem == pl ? null : quem;
		bool deu = d.Id switch
		{
			"nada" => DesejoDeNada(pl, s),
			"dinheiro" => DesejoDeDinheiro(quem, s),
			"marcos" => DesejoDeMarcos(quem, s),
			Terra417 or Namek417 => ConcederDesejo417(pl, s, d.Id),
			Desejos.IdDeResetarAsSkills => DesejoDeResetarAsSkills(pl, s),   // (2026-12-09, o pedido 357) so pra quem pede
			"tecnologia" => DesejoDeTecnologia(quem, s),
			"reviver" => DesejoDeReviver(pl, s, alvo),
			"juventude" => DesejoDeJuventude(pl, s, alvo),
			"poder" => DesejoDePotencial(quem, s),   // (2026-10-29) o poder VIROU a liberacao do potencial (o pedido 156)
			"inteligencia" => DesejoDeInteligencia(quem, s),
			"juventude_alheia" => DesejoDeJuventudeAlheia(pl, s, alvo),
			"curar_planeta" => DesejoDeCurarPlaneta(pl, s, alvo),
			"reviver_todos" => DesejoDeReviverTodos(pl, s),
			"matar" => DesejoDeMatar(pl, s, alvo),
			"supremo" => DesejoSupremo(pl, s, pl),
			Desejos.IdDaDancaDaFusao => DesejoDaDancaDaFusao(quem, s),
			// (2026-10-31, os pedidos 196 e 197) a chave da Sala do Tempo, e a sala mais perto (so das Black Star) -- `GameServer.ChaveDaSala.cs`
			Desejos.IdDaChaveDaSala => DesejoDaChaveDaSala(quem, s),
			Desejos.IdDaSalaMaisProxima => DesejoDaSalaMaisProxima(pl, s),
			_ => false,
		};
		_presenteado = null;
		if (!deu && quem != pl) Avisar(pl, $"o desejo não pôde ir para {quem.Name} -- nenhum pedido foi gasto.");
		return deu;
	}

	/// <summary>(2026-12-24, o pedido 484) Quem esta ganhando de PRESENTE o desejo que outro pediu, enquanto ele se realiza.</summary>
	private ServerPlayer? _presenteado;

	/// <summary>
	/// (2026-12-24, o pedido 484) O NOME NO ANUNCIO DO DESEJO: o que se ve. O do presente e o da lista de CONHECIDOS em que ele foi escolhido ("Kuririn"),
	/// que diz a pessoa e nao o corpo: "faz o pedido para Goku", logo depois de clicar em Kuririn, contava quem era aquele Goku.
	/// </summary>
	private string NomeNoDesejo(ServerPlayer pl) => pl == _presenteado ? pl.Name : pl.NomeVisto;

	/// <summary>
	/// (2026-10-29) OS DESEJOS DE SI MESMO QUE PODEM IR PRA OUTRA PESSOA -- o pedido 168, o dono: *"Permita q todas as esferas comuns e black
	/// star vc tenha a opção de fazer o pedido ter efeito em outra pessoa, assim vai abrir uma lista dos jogadores online q vc conhece, e vc
	/// realiza o pedido pra ela"* (e o Super Shenlong tambem, quando quem reuniu as sete faz o pedido: ele passa pelo mesmo `Conceder`). O
	/// "pra quem?" do menu (`EntradaDoDesejo`) lista voce e os conhecidos online (`ConhecidosOnline`); o pedido viaja com o "#id" de quem
	/// recebe. FICAM DE FORA, de proposito: o supremo (seria condenar alguem a morrer em um ano) e o corpo Saiyajin (a troca de corpo do
	/// Zamasu; desde 2026-12-07, o pedido 307, so do Super Shenron e sem procuracao) -- e a juventude e os desejos de alvo, que ja tem o seu.
	/// (2026-12-09, o pedido 357) E o reset das skills: refazer a arvore de outra pessoa sem ela pedir nao e presente.
	/// </summary>
	internal static readonly HashSet<string> DesejosPraOutro = new(StringComparer.Ordinal)
		{ "dinheiro", "marcos", "tecnologia", "poder", "inteligencia", Desejos.IdDaDancaDaFusao,
		  // (2026-10-31, o pedido 196) a chave da Sala do Tempo tambem se pede pra um amigo -- e um item, como a riqueza
		  Desejos.IdDaChaveDaSala };

	/// <summary>(2026-10-29) Os jogadores ONLINE que <paramref name="pl"/> CONHECE (a aba People) -- quem pode receber o desejo dele.</summary>
	private List<ServerPlayer> ConhecidosOnline(ServerPlayer pl) =>
		[.. _players.Values.Where(o => o != pl && EhPessoa(o) && !EhCadaver(o) && pl.Social.Conhece(o.Assinatura))];

	/// <summary>(2026-10-29) QUEM RECEBE O DESEJO: o "#id" de um conhecido online, ou quem pede. Nulo = o "#id" nao e de ninguem que ele conheca online.</summary>
	private ServerPlayer? QuemRecebe(ServerPlayer pl, string alvo)
	{
		if (!alvo.StartsWith('#')) return pl;
		if (!int.TryParse(alvo.AsSpan(1), out int id)) return null;
		if (id == pl.Id) return pl;
		// (2026-11-01, o pedido 212) o desejo nao vai pra um personagem da mesma conexao -- ver `GameServer.MesmoIp.cs`
		ServerPlayer? quem = ConhecidosOnline(pl).FirstOrDefault(o => o.Id == id);
		return RecusaPeloMesmoIp(pl, quem) ? null : quem;
	}

	/// <summary>(2026-10-29) Por que <paramref name="quem"/> nao pode receber este desejo agora -- nulo = pode. O "pra quem?" do menu apaga a escolha.</summary>
	private string? PorQueNaoRecebe(string id, ServerPlayer quem) => id switch
	{
		"marcos" when JaPediuMarcos(quem) => "já pediu Marcos ao dragão (é uma vez por vida)",
		Desejos.IdDaDancaDaFusao when SabeDancar(quem) => "já sabe a Dança da Fusão",
		"poder" => PorQueNaoLiberaOPotencial(quem),
		"tecnologia" => RecusaDaTecnologia(quem),
		_ => null,
	};

	// =====================================================================
	// OS EFEITOS
	// =====================================================================
	/// <summary>
	/// "Nothing (Waste Wish)" -- `WishTable.dm:152-155`. `WishPower*=1.1`.
	///
	/// AQUI ELE FICA, e no DM ele nao ficava (defeito 5 do cabecalho). E a unica leitura em que a opcao
	/// significa alguma coisa -- e o efeito e inofensivo: o `Poder` so sobe patamar, e todo patamar ja
	/// e trivialmente satisfeito.
	/// </summary>
	private bool DesejoDeNada(ServerPlayer pl, SetDeEsferas s)
	{
		double gordo = 1 + (Desejos.GordoDoDesejoVazio - 1) * FatorDoDragao(s);
		s.Poder *= gordo;
		SalvarEsferas();
		AnunciarDesejo($"{pl.NomeVisto} não pede nada -- e as esferas de {s.NomeDoDragao} ficam mais fortes.");
		Avisar(pl, $"o poder do set sobe para {s.Poder:N0}.");
		return true;
	}

	/// <summary>
	/// "Cash" -- `WishTable.dm:306-309`. `originator.zenni+=50000000`. (2026-12-09, o pedido 359) DESVIO DO DM: nas esferas comuns (o set
	/// de jogador, as copias dele e o Porunga) sao 3.000.000 divididos pelos pedidos que o set TEM -- 3 milhoes com 1 pedido, 1,5 milhao com
	/// 2, 1 milhao com 3; as Black Star continuam com 5 x os 50 milhoes do DM. A conta e a do Core (`Desejos.ZeniDoDesejoNoDragao`), a mesma
	/// das duas janelas.
	/// </summary>
	private bool DesejoDeDinheiro(ServerPlayer pl, SetDeEsferas s)
	{
		double zeni = Desejos.ZeniDoDesejoNoDragao(FatorDoDragao(s), s.Desejos);
		pl.Ficha.Zeni += zeni;
		Persistir(pl);
		AnunciarDesejo($"{NomeNoDesejo(pl)} pede RIQUEZA a {s.NomeDoDragao}!");
		Avisar(pl, $"você recebe {zeni:N0} zeni. No bolso: {pl.Ficha.Zeni:N0}.");
		return true;
	}

	/// <summary>
	/// "Milestones" -- `WishTable.dm:360-371`. **UMA VEZ POR PERSONAGEM, PRA SEMPRE.**
	///
	/// O DM mantem dois contadores (`totalskillpoints` e `skillpoints`/`availablepoints`) e soma 2 nos
	/// dois; aqui isso e uma chamada so, porque o <see cref="Jandirus.Core.Skills.SkillBook.Conceder"/>
	/// ja e o funil desses dois contadores -- e o cabecalho dele explica por que eles sao dois.
	///
	/// A RECUSA NAO CONSOME, e nesse ponto o port e mais generoso que o original de proposito: la o
	/// `else` recusa E imprime "cancels [usr]'s wish" **sem devolver `TRUE`**, entao o pedido ja tinha
	/// sido gasto pelo `WishCount+=DidWish` da :176. Cobrar um pedido por uma recusa que o proprio jogo
	/// nao avisa de antemao e defeito, e nao design.
	/// </summary>
	private bool DesejoDeMarcos(ServerPlayer pl, SetDeEsferas s)
	{
		if (JaPediuMarcos(pl))
		{
			Avisar(pl, "você já pediu Marcos ao dragão uma vez -- e é uma vez por vida. "
					 + "Nenhum pedido foi gasto.");
			return false;
		}

		// (2026-10-21) o Super da os 15 dele, e nao os 40 do fator (dono: *"pra n ficar muito broken"*)
		int marcos = MarcosNoDragao(s);
		pl.Ficha.wishedpoints += marcos;
		pl.Livro?.Conceder(marcos);
		MandarSkills(pl, forcar: true);
		Persistir(pl);

		AnunciarDesejo($"{NomeNoDesejo(pl)} pede SABEDORIA a {s.NomeDoDragao}!");
		Avisar(pl, $"você ganha {marcos} Marcos. Livres agora: {pl.Livro?.MarcosLivres ?? 0}.");
		return true;
	}

	/// <summary>`if(originator.wishedpoints)` (`WishTable.dm:361`). Quem recusa e o menu do dragao perguntam aqui.</summary>
	private static bool JaPediuMarcos(ServerPlayer pl) => pl.Ficha.wishedpoints > 0;

	// (2026-12-15, o pedido 401) A formula usa o quadrado do nivel. Zero nao da XP e 100 ja e o teto.
	private static string? RecusaDaTecnologia(ServerPlayer quem)
	{
		if (quem.Ficha.techskill <= 0) return "No nível 0 de Tecnologia este desejo não concede experiência.";
		if (quem.Ficha.techskill >= Jandirus.Core.Tech.CatalogoDeObras.TechMaximoDoDm) return "A Tecnologia já atingiu o nível máximo de 100.";
		return null;
	}

	/// <summary>
	/// "Technology" -- `WishTable.dm:376-382`.
	///
	/// ============================ O LIVRO VIROU O ESTUDO, E O NUMERO E O MESMO ============================
	/// O DM cria um `/obj/items/Research_Book` no chao com `IntPower = 100 * techskill**2` -- ou seja o
	/// item e um recipiente pra esse XP, e estudar e o que o transforma em nivel. Este port **nao tem
	/// item no chao** (`GameServer.Mochila.cs:101`: *"LARGAR APAGA, por enquanto"*), e inventar um
	/// recipiente de mochila que so serve pra ser aberto seria um passo a mais e nenhuma regra a mais.
	///
	/// Entao o desejo entrega **o mesmo XP, pela porta de estudo de producao** (`Fighter.Estudar`, que
	/// e quem aplica o `techmod` e sobe o nivel). A formula e literal; o que mudou foi o embrulho.
	/// ==================================================================================================
	/// </summary>
	private bool DesejoDeTecnologia(ServerPlayer pl, SetDeEsferas s)
	{
		double xp = Desejos.XpDoDesejoDeTecnologia(pl.Ficha.techskill) * FatorDoDragao(s);
		int subiu = pl.Ficha.Estudar(xp);
		MandarCatalogoDeObras(pl);
		Persistir(pl);

		AnunciarDesejo($"{NomeNoDesejo(pl)} pede CONHECIMENTO a {s.NomeDoDragao}!");
		Avisar(pl, $"um tratado inteiro se derrama na sua cabeça: {xp:N0} de estudo"
				 + (subiu > 0 ? $" -- tecnologia sobe pra {pl.Ficha.techskill:0}." : "."));

		// O DM tambem soma `techcost += 50*techskill` no livro -- e o custo de LER aquele item, um campo
		// do proprio objeto. Sem o objeto nao ha o que encarecer, e por isso ele nao tem porte: nao e um
		// efeito no personagem.
		return true;
	}

	/// <summary>
	/// "Intelligence" -- `WishTable.dm:372-375`. `genome.add_to_stat("Tech Modifier", 2)`.
	///
	/// O `"Tech Modifier"` do DM ja tem tradução firmada neste port: `EfeitosDeSkill.cs:58` mapeia essa
	/// chave exata pro campo `techmod`. Reusar o mapa e o que impede duas respostas pra mesma pergunta.
	/// </summary>
	private bool DesejoDeInteligencia(ServerPlayer pl, SetDeEsferas s)
	{
		pl.Ficha.techmod += Desejos.PontosDeInteligencia * FatorDoDragao(s);
		Persistir(pl);

		AnunciarDesejo($"{NomeNoDesejo(pl)} pede INTELIGÊNCIA a {s.NomeDoDragao}!");
		Avisar(pl, $"tudo parece mais simples: multiplicador de aprendizado agora {pl.Ficha.techmod:0.##}.");
		return true;
	}

	/// <summary>
	/// "Youth" -- `WishTable.dm:296-305`. `Age = 25`, ou 10 no alerta "Make extremely young?".
	///
	/// O ALERTA VIROU ARGUMENTO (`db_desejar juventude extremo`), como o resto. E os DOIS campos de
	/// idade sao escritos: `ServerPlayer.Idade` (o que vai pro disco) e `Fighter.Idade` (o que a conta
	/// de BP le) -- o mesmo par que o `Restore_Youth` do lote G8 ja documenta. Escrever um so deixaria
	/// o poder e a ficha contando idades diferentes ate o proximo login.
	/// </summary>
	private bool DesejoDeJuventude(ServerPlayer pl, SetDeEsferas s, string arg)
	{
		int idade = string.Equals(arg.Trim(), "extremo", StringComparison.OrdinalIgnoreCase)
			? Desejos.IdadeDaJuventudeExtrema
			: Desejos.IdadeDaJuventude;

		int ficou = PorIdade(pl, idade);
		AnunciarDesejo($"{pl.NomeVisto} pede JUVENTUDE a {s.NomeDoDragao}!");
		Avisar(pl, $"os anos escorrem de você: o seu corpo volta a ter {ficou}."
				 + (idade < Desejos.IdadeDaJuventude
					? " (e um corpo tão novo carrega menos poder que um adulto -- você escolheu isso.)"
					: ""));
		return true;
	}

	/// <summary>
	/// "Make Somebody Else Young" -- `WishTable.dm:275-295`.
	///
	/// ============================ DUAS DIFERENCAS DO DM, E AS DUAS SAO MEDIDAS ============================
	///   1. **O alvo tem que estar AO ALCANCE DO DRAGAO.** O original lista todo mob com client do
	///      mundo inteiro (`for(var/mob/M) if(M.client)`), o que faz do desejo um alcance global sem
	///      consentimento. Aqui ele alcanca quem esta diante do dragao -- o mesmo raio da invocacao.
	///   2. **Nunca 10 anos.** O alerta "Make extremely young?" do DM vale pro ALVO, e neste port isso
	///      seria um debuff: `Envelhecimento.DivisorDeIdade` da 1,00 aos 25 e 0,91 aos 10. O proprio
	///      port ja decidiu isso uma vez, no `Restore_Youth` do cargo (*"um Grand Kai poderia
	///      rejuvenescer um desafeto pra derrubar o poder dele"*), e ligar la e esquecer aqui e a
	///      armadilha nomeada. Em outro: **25, o auge**. Quem quiser ser crianca pede pra si.
	/// ==================================================================================================
	/// </summary>
	private bool DesejoDeJuventudeAlheia(ServerPlayer pl, SetDeEsferas s, string nome)
	{
		ServerPlayer? alvo = EscolherAlvo(pl, VivosAoAlcanceDoDragao(pl), nome,
										  "quem você quer rejuvenescer", RodapeDoAlcance);
		if (alvo == null) return false;

		int ficou = PorIdade(alvo, Desejos.IdadeDaJuventude);
		AnunciarDesejo($"{pl.NomeVisto} pede a {s.NomeDoDragao} a JUVENTUDE de {alvo.NomeVisto}!");
		Avisar(alvo, $"os anos escorrem de você: o seu corpo volta a ter {ficou}.");
		Avisar(pl, $"{alvo.NomeVisto} volta ao auge.");
		return true;
	}

	/// <summary>
	/// OS CAMPOS DE IDADE, num lugar so -- ver `DesejoDeJuventude`. (2026-10-17) Os meses zeram: o `Age = N` do DM nao guarda decimo.
	///
	/// (2026-12-02, o pedido 281) A JUVENTUDE LIVRA DA VELHICE: *"se ele pedir pras esferas pra voltar a juventude ele se livra disso assim
	/// recomecando quando ele atingir a idade do lifespan novamente"*. Tudo o que a velhice faz sai da idade, entao basta po-la de volta --
	/// e zerar tambem o resto do ano no relogio (o carimbo = agora), e nunca ACIMA do auge da raca: o Saibaman (auge 10, lifespan 15) aos
	/// 25 cairia dez anos alem da vida (`Envelhecimento.NoMaximoOAuge`). O Restore_Youth do cargo passa por aqui tambem. Devolve a idade
	/// que ficou.
	/// </summary>
	private int PorIdade(ServerPlayer quem, int idade)
	{
		int antes = quem.Idade;
		idade = (int)Jandirus.Core.Races.Envelhecimento.NoMaximoOAuge(quem.Ficha.Race, idade);
		(bool, bool) jovemAntes = DarAIdade(quem, idade);   // (2026-12-23, o pedido 482) a do corpo tambem
		quem.MesesDaIdade = 0;
		quem.IdadeContadaAteMs = RelogioDaIdadeMs();
		quem.Ficha.Idade = idade;
		AIdadeMudou(quem, antes, jovemAntes: jovemAntes);
		quem.Ficha.Statify();
		AplicarPoderes(quem);
		MandarFicha(quem);
		Persistir(quem);
		return idade;
	}

	/// <summary>
	/// "Revive" -- `WishTable.dm:214-237`.
	///
	/// ============================ ELE **NAO** E O `Revive` DE CARGO, E ISSO FOI MEDIDO ============================
	/// A Fase 0 fez a pergunta certa: o desejo respeita a contagem de ressurreicoes? A fonte responde,
	/// e responde as duas metades:
	///
	///   * **RESPEITA o `aged_out`** -- o DM pula quem morreu de velhice em TODOS os caminhos de revive
	///     (`WishTable.dm:222` aqui, `:245` no Revive-All, `ProceduralSpace.dm:1609` no Super Shenron, e
	///     as duas guardas de `Death.dm:144` e `:164`). Seis lugares dizendo a mesma coisa;
	///   * **IGNORA o `ResurrectedCount`** -- este proc chama `ReviveMe()` direto (:229) e **nao encosta**
	///     no contador. Quem soma 1 nele e so o verb de CARGO (`OtherworldRankSkills.dm:237`), e e la que
	///     mora o preco (*"a partir da 2a volta, quem ressuscita morre no lugar"*).
	///
	/// **A esfera e a excecao que o preco do cargo nao alcanca**, e a decisao esta na fonte e nao num
	/// palpite. E e por isso que este caminho **nao** reusa o `RessuscitarG4`: reusa-lo "porque ja
	/// existe" faria o desejo somar no contador e MATAR quem pediu -- um castigo que o original nao
	/// cobra. Ele entra por `Combate.Reviver` + `Persistir`, como o proprio `RessuscitarG4` faz.
	/// ========================================================================================================
	///
	/// O "Summon them to you?" do DM (:217) tambem virou o padrao: o revivido **e puxado** pra perto,
	/// que e o ramo "Yes". Sem modal nao ha como perguntar, e deixar o ressuscitado onde o cadaver caiu
	/// e o ramo que nao serve pra nada -- ele acordaria sozinho num campo qualquer.
	/// </summary>
	private bool DesejoDeReviver(ServerPlayer pl, SetDeEsferas s, string nome)
	{
		ServerPlayer? alvo = EscolherAlvo(pl, MortosQueVoltam(), nome, "quem você quer trazer de volta",
										  " -- e quem morreu de VELHICE não volta por nenhum desejo");
		if (alvo == null) return false;

		Ressuscitar(alvo, pl.Zone, new Vec2(pl.Pos.X, pl.Pos.Y + 2 * ZoneCollision.TileSize));
		AnunciarDesejo($"{pl.NomeVisto} pede a {s.NomeDoDragao} a VIDA de {alvo.NomeVisto}!");
		Avisar(alvo, $"{s.NomeDoDragao} te arranca do Outro Mundo. Você está VIVO.");
		return true;
	}

	/// <summary>
	/// "Revive-All" -- `WishTable.dm:238-251`. Todos os mortos, menos os de velhice.
	///
	/// E ele **NAO EXISTE NO PORUNGA**: o gate `Wishs<=2` (:142) o tira de qualquer set de tres
	/// pedidos, e o eterno de Namek tem tres por define. Essa e a diferenca mecanica inteira entre os
	/// dois dragoes, e ela mora no <see cref="DesejoDef.SoAteDoisPedidos"/>.
	/// </summary>
	private bool DesejoDeReviverTodos(ServerPlayer pl, SetDeEsferas s)
	{
		List<ServerPlayer> mortos = MortosQueVoltam();
		if (mortos.Count == 0)
		{ Avisar(pl, "não há ninguém para trazer de volta. Nenhum pedido foi gasto."); return false; }

		var destino = new Vec2(pl.Pos.X, pl.Pos.Y + 2 * ZoneCollision.TileSize);
		foreach (ServerPlayer m in mortos)
		{
			Ressuscitar(m, pl.Zone, destino);
			Avisar(m, $"{s.NomeDoDragao} chama todos os mortos de volta -- e você atende.");
		}

		AnunciarDesejo($"{pl.NomeVisto} pede a {s.NomeDoDragao} a VIDA DE TODOS! "
					 + $"{mortos.Count} guerreiro(s) voltam.");
		return true;
	}

	/// <summary>
	/// O REVIVE DO DESEJO, num lugar so -- as duas chamadas (`Revive` e `Revive-All`) passam por aqui.
	///
	/// `dead=0` + `ReviveMe()` + tirar a auréola + puxar (`WishTable.dm:228-234`). O `Combate.Reviver`
	/// e a porta de producao: e ele que remonta membro a membro, incluindo o decepado. **Sem tocar no
	/// `ResurrectedCount`** -- ver o cabecalho do `DesejoDeReviver`.
	/// </summary>
	private void Ressuscitar(ServerPlayer alvo, ZoneKey zona, Vec2 onde)
	{
		alvo.Combate.Reviver(1, SegundosDeCarencia);
		alvo.Ficha.Ki = alvo.Ficha.MaxKi;
		alvo.Ficha.stamina = alvo.Ficha.maxstamina;
		alvo.RelogioDaMorte = 0;
		AjustarGanhoDoRabo(alvo);
		alvo.Ficha.Statify();
		PuxarParaG4(alvo, zona, onde);
		MandarFicha(alvo);
		Persistir(alvo);
	}

	/// <summary>
	/// "Kill Somebody" -- `WishTable.dm:310-326`. **A INTENCAO, e nao a letra.**
	///
	/// ============================ TRES DEFEITOS EMPILHADOS NO ORIGINAL ============================
	///   1. **nenhum ramo mata** -- os dois `if` imprimem a mesma frase e ninguem encosta no alvo;
	///   2. **a comparacao esta invertida** em relacao ao proprio prompt (*"If their power exceeds the
	///      creators power, it won't work!"*): `if(expressedBP >= TrueWishPower)` cai no ramo dito de
	///      sucesso quando o alvo e o mais FORTE;
	///   3. **o numero comparado nao e o `TrueWishPower`**: a chamada de :170 passa o `WishPower` CRU.
	///
	/// A decisao esta escrita no cabecalho do arquivo: **portar a intencao**. Mata quem for mais fraco
	/// que o poder do set; contra quem for mais forte, falha (e a falha nao devolve o pedido -- e o que
	/// o original faz, e e o risco que o desejo tem).
	///
	/// O `expressedBP` E O NUMERO CERTO, e e do DM: quem esconde o poder (sigilo/supressao) parece mais
	/// fraco e fica mais facil de matar. E a mesma escolha do `DragonObject/Kill()`.
	/// E A MORTE VAI PELA PORTA UNICA (`Combate.Morrer`) -- escrever `dead = true` na mao deixaria um
	/// morto sem relogio da morte, o defeito que o `GameServer.Sol.cs` ja documenta.
	/// ==========================================================================================
	/// </summary>
	private bool DesejoDeMatar(ServerPlayer pl, SetDeEsferas s, string nome)
	{
		ServerPlayer? alvo = EscolherAlvo(pl, VivosAoAlcanceDoDragao(pl), nome,
										  "quem você quer matar", RodapeDoAlcance);
		if (alvo == null) return false;

		AnunciarDesejo($"{pl.NomeVisto} pede a {s.NomeDoDragao} a MORTE de {alvo.NomeVisto}!");

		if (alvo.Ficha.expressedBP >= s.Poder * FatorDoDragao(s))
		{
			AnunciarDesejo($"...e {alvo.NomeVisto} é forte demais para as esferas. O desejo FALHA.");
			Avisar(alvo, "algo tentou apagar você do mundo -- e não conseguiu.");
			return true;   // consumiu: o pedido foi feito, e falhar e o risco dele
		}

		alvo.Combate?.Morrer(ignorarSeguro: true);
		MandarFicha(alvo);
		Persistir(alvo);
		AnunciarDesejo($"...e {alvo.NomeVisto} cai sem um som.");
		GD.Print($"[esferas] {pl.Name} MATOU {alvo.Name} com um desejo (set {s.Etiqueta})");
		return true;
	}

	/// <summary>
	/// "Heal Planet" -- `WishTable.dm:327-342`.
	///
	/// ============================ ELE PASSA PELO `RessuscitarPlaneta`, E ISSO ESTAVA ESCRITO ============================
	/// O `GameServer.Destruicao.cs` ja tinha a ordem, de antes desta fase existir: *"Se a Fase 2 portar
	/// 'Heal Planet', ela tem que passar pelo `RessuscitarPlaneta` daqui e nao por um caminho proprio"*.
	/// E o motivo esta la tambem: o desejo do original zera `isDestroyed` e **nao tira da
	/// `PlanetDisableList`**, entao o planeta volta a morrer no boot seguinte -- foi justamente isso que
	/// o verb de admin (escrito depois) veio consertar. Portar a letra seria portar o bug.
	/// ==========================================================================================================
	/// </summary>
	private bool DesejoDeCurarPlaneta(ServerPlayer pl, SetDeEsferas s, string nome)
	{
		List<(string Chave, string Nome, ZoneKey Zona)> mortos = MundosMortos();

		if (mortos.Count == 0)
		{ Avisar(pl, "nenhum mundo foi destruído. Nenhum pedido foi gasto."); return false; }

		if (nome.Length == 0)
		{
			Avisar(pl, "que mundo? " + string.Join(", ", mortos.Select(m => m.Nome)));
			return false;
		}

		// PELA CHAVE PRIMEIRO, pelo nome depois. A chave e a identidade do mundo no livro dos mortos
		// (`EstadoDaMorte.Chave`: o nome do pre-feito, `#seed` do gerado) e e ela que a janela de desejos manda:
		// dois mundos gerados podem ter o mesmo nome, e pelo nome o desejo curaria o primeiro da lista.
		(string Chave, string Nome, ZoneKey Zona) alvo = mortos.FirstOrDefault(
			m => string.Equals(m.Chave, nome, StringComparison.Ordinal));
		if (alvo.Nome == null)
			alvo = mortos.FirstOrDefault(m => string.Equals(m.Nome, nome, StringComparison.OrdinalIgnoreCase));

		if (alvo.Nome == null)
		{ Avisar(pl, $"'{nome}' não está na lista dos mundos mortos. Nenhum pedido foi gasto."); return false; }

		if (!RessuscitarPlaneta(alvo.Zona))
		{ Avisar(pl, $"{alvo.Nome} não está na lista de mortos. Nenhum pedido foi gasto."); return false; }

		AnunciarDesejo($"{pl.NomeVisto} pede a {s.NomeDoDragao} que {NomeDoPlaneta(alvo.Nome)} VOLTE A EXISTIR!");
		return true;
	}

	/// <summary>
	/// (2026-12-09, o pedido 357) "RESETAR AS SKILLS" -- sem par no DM, no lugar do "Super Saiyan" (`WishTable.dm:409-455`), que saiu da
	/// tabela no mesmo pedido. O dono: *"tira os pedidos da esferas de poder liberar super saiyajins, e tb faca com q n de pra rembolsar
	/// milestone das skills somente se usar as esferas pra resetar as skills"*. Esquece toda skill comprada com Marcos e devolve todos
	/// eles (<see cref="ResetarAsSkills"/>); o resto do livro fica. Em todo dragao, e SO PRA QUEM PEDE (fora de <see cref="DesejosPraOutro"/>).
	///
	/// A RECUSA NAO CONSOME, como a dos Marcos: quem nao comprou nada nao gasta o pedido -- e a janela ja apaga a linha com o mesmo motivo
	/// (`GameServer.MenuDoDragao.cs`).
	/// </summary>
	private bool DesejoDeResetarAsSkills(ServerPlayer pl, SetDeEsferas s)
	{
		if (OResetLeva(pl).Count == 0)
		{
			Avisar(pl, "você não tem nenhuma skill comprada com Marcos pra resetar. Nenhum pedido foi gasto.");
			return false;
		}
		(List<string> esquecidas, int voltaram) = ResetarAsSkills(pl);
		MandarSkills(pl, forcar: true);
		Persistir(pl);
		AnunciarDesejo($"{pl.NomeVisto} pede a {s.NomeDoDragao} um recomeço para as suas skills!");
		Avisar(pl, $"você esquece {esquecidas.Count} skill(s) e recebe {voltaram} Marco(s) de volta -- {pl.Livro.MarcosLivres} livre(s) agora.");
		GD.Print($"[server] {pl.Name} resetou as skills pelo desejo a {s.NomeDoDragao}: {esquecidas.Count} esquecida(s), +{voltaram} marco(s)");
		return true;
	}

	/// <summary>
	/// O DESEJO DE PODER -- desde 2026-10-29 a LIBERACAO DO POTENCIAL, e nada de poder bruto (o pedido 156, o dono: *"o pedido de ganho de
	/// poder ta muito apelao da blackstar, um jogador foi de 300m pra 3B com 1 pedido, pedir poder deveria mesclar com o pedido de pedir pra
	/// liberar o potencial entao ao pedir poder vc ganharia potential unlock, e nao so poder bruto, de nenhuma esfera"*). O "Liberar o meu
	/// potencial", que era a regra do dono em duas datas sem par no `WishTable.dm`, entrou aqui e saiu da tabela:
	///   * (2026-10-13) *"adicione a forma "ORANGE" pros nameks, essa forma tem o mesmo buff do beast, porem vc aprende
	///     pedindo pras esferas pra liberar seu potencial"*;
	///   * (2026-10-15, v0.3.0) *"shenlong poderia ter um desejo pra liberar o potencial, e caso seja feito por um namek ele
	///     ganha alem do potential unlocked, ele ganha a forma mistica e orange. [...] outras racas podem pedir unlock potential em
	///     qualquer momento, mas so ganham a liberacao de potencial, mais nada."*
	///
	/// TODA RACA PEDE, e cada uma recebe o que e dela:
	///   * QUALQUER RACA: o banco do potencial se solta pelo fator DESTE dragao (`Desejos.LiberacaoDoPoder`: 1,5x no Shenlong, no Porunga e
	///     nos sets de jogador, 2x nas Black Star, 3x no Super Shenlong), pela MESMA porta do Guru, da Agua e do Unlock
	///     (<see cref="LiberarOPotencial"/>), sem a recarga de uma hora: o desejo e o dragao;
	///   * O NAMEKUSEIJIN, alem dele, o MISTICO se ainda nao o tem (<see cref="ConcederMistico"/>) e o ORANGE (`Forma.Liberar`) -- `Liberar` e
	///     nao `Entrar`: a estreia da forma fica pro dia em que ele apertar o C. O Orange e dele NA HORA com o poder do ki divino (o BP base
	///     no requisito pessoal, <see cref="RequisitoDeGodKi"/>); abaixo dele, o Orange fica GUARDADO (`Fighter.orangeDoDragao`) e desperta
	///     quando o poder alcancar o requisito, com o aviso no chat (<see cref="ConferirOPresenteDoDragao"/>; o pedido 157, o dono: *"se ele
	///     tiver menos q o poder necessario pra god ki, ele libera a forma de forma escondida, e ao bater a meta de god ki o chat vai avisar q
	///     finalmente um presente do shenlong vai poder fazer efeito"*). Ate 2026-10-29, abaixo do requisito o Namekuseijin nao pedia.
	///
	/// A RECUSA NAO CONSOME, e o menu do dragao apaga a linha pelo MESMO motivo (<see cref="PorQueNaoLiberaOPotencial"/>).
	/// </summary>
	private bool DesejoDePotencial(ServerPlayer pl, SetDeEsferas s)
	{
		if (PorQueNaoLiberaOPotencial(pl) is { } recusa)
		{
			Avisar(pl, recusa + " Nenhum pedido foi gasto.");
			return false;
		}

		bool namek = EhNamekuseijinDoDesejo(pl);
		AnunciarDesejo(namek
			? $"{NomeNoDesejo(pl)} pede PODER a {s.NomeDoDragao} -- e o dragão solta o potencial dele, e dá muito mais!"
			: $"{NomeNoDesejo(pl)} pede PODER a {s.NomeDoDragao} -- e o dragão solta o potencial que dormia nele!");
		if (pl.Ficha.TemPotencialGuardado)
			LiberarOPotencial(pl, pl, Desejos.LiberacaoDoPoder(FatorDoDragao(s)), autor: s.NomeDoDragao, comRecarga: false);
		if (namek)
		{
			ConcederMistico(pl, s.NomeDoDragao);
			string orange = Jandirus.Core.Forms.Catalogo.IdOrange;
			if (!pl.Forma.Despertou(orange) && pl.Ficha.orangeDoDragao.Length == 0)
			{
				bool comOKiDivino = RequisitoDoPotencialIgnoradoDeTeste || pl.Ficha.BP >= RequisitoDeGodKi(pl);
				if (comOKiDivino)
				{
					pl.Forma.Liberar(orange);
					Avisar(pl, "e algo a mais desperta junto: a forma ORANGE é sua. Aperte C.");
				}
				else
				{
					// O PRESENTE GUARDADO, sem numero na frase (a regra principal do BP): so o ponto, o poder do ki divino
					pl.Ficha.orangeDoDragao = s.NomeDoDragao;
					Avisar(pl, $"e {s.NomeDoDragao} deixa em você um presente que ainda dorme: a forma ORANGE desperta no dia em que o seu poder alcançar o do ki divino.");
				}
			}
		}
		Persistir(pl);
		HabilidadesMudaram(pl);
		ReapresentarOCorpo(pl);
		return true;
	}

	/// <summary>
	/// POR QUE ESTE CORPO NAO PODE PEDIR PODER AGORA -- nulo = pode. A recusa do desejo e a linha apagada do menu do dragao perguntam aqui, e
	/// por isso as duas dizem a mesma coisa:
	///   * quem nao e Namekuseijin: so o banco do potencial, entao so quem tem o que soltar (2026-10-26: `PorQueNaoLibera`, sem a recarga);
	///   * o Namekuseijin: enquanto houver banco, ou faltar o Mistico ou o Orange (o Orange guardado conta como dado). Desde 2026-10-29 o
	///     poder do ki divino nao e mais portao: abaixo dele o Orange fica guardado (ver <see cref="DesejoDePotencial"/>).
	/// </summary>
	private string? PorQueNaoLiberaOPotencial(ServerPlayer pl)
	{
		if (!EhNamekuseijinDoDesejo(pl))
			return PorQueNaoLibera(pl, comRecarga: false, proprio: true);

		if (pl.Ficha.TemPotencialGuardado || !pl.Forma.Despertou(Jandirus.Core.Forms.Catalogo.IdMistico)) return null;
		if (pl.Forma.Despertou(Jandirus.Core.Forms.Catalogo.IdOrange))
			return "O dragão já liberou tudo o que dormia em você.";
		if (pl.Ficha.orangeDoDragao.Length > 0)
			return "O presente do dragão já dorme em você: a forma ORANGE desperta quando o seu poder alcançar o do ki divino.";
		return null;
	}

	/// <summary>
	/// (2026-10-29) O PRESENTE DO DRAGAO QUE DORMIA DESPERTA (o pedido 157): o Namekuseijin que pediu PODER abaixo do ki divino guardou o
	/// Orange (`Fighter.orangeDoDragao`, o nome do dragao); no tique em que o BP base dele alcanca o requisito pessoal
	/// (<see cref="RequisitoDeGodKi"/>), a forma e dele e o chat avisa. Roda no laco de 5 Hz por jogador, pelo despertar do Super
	/// Namekuseijin (`ConferirODespertarDoSuperNamekuseijin`, o mesmo "a forma chega quando o poder chega"), e sai na primeira pergunta pra
	/// quem nao guarda presente.
	/// </summary>
	private void ConferirOPresenteDoDragao(ServerPlayer pl)
	{
		var f = pl.Ficha;
		if (f.orangeDoDragao.Length == 0) return;
		if (f.BP < RequisitoDeGodKi(pl)) return;
		string dragao = f.orangeDoDragao;
		f.orangeDoDragao = "";
		pl.Forma.Liberar(Jandirus.Core.Forms.Catalogo.IdOrange);
		Persistir(pl);
		HabilidadesMudaram(pl);
		Avisar(pl, $"finalmente o presente de {dragao} faz efeito: o seu poder alcançou o do ki divino, e a forma ORANGE desperta em você. Aperte C.");
		GD.Print($"[desejo] o presente de {dragao} despertou em {pl.Name}: o Orange");
	}

	/// <summary>O desejo olha a RACA de quem pede, como o menu fazia: o Namekuseijin (`Catalogo.RacaNamekuseijin`).</summary>
	private static bool EhNamekuseijinDoDesejo(ServerPlayer pl) =>
		string.Equals(pl.Race, Jandirus.Core.Forms.Catalogo.RacaNamekuseijin, StringComparison.OrdinalIgnoreCase);

	/// <summary>DEFEITO INJETADO (`--v030teste`): o Namekuseijin abaixo do ki divino ganha o Orange NA HORA, sem o presente guardado.</summary>
	internal static bool RequisitoDoPotencialIgnoradoDeTeste;

	/// <summary>
	/// "Strongest in the Universe" -- `WishTable.dm:198-204` + `proc/sw_strongest_wish` (:102-113).
	///
	/// ============================ ELE NAO E UM BUFF: E UMA SENTENCA ============================
	/// BP = **o DOBRO do maior poder do jogo** (players E NPCs, mais o teto historico `TopBP`), e
	/// `sw_doom_year = Year + 1`. Quando o prazo vence (`Aging.dm:114-122`), o personagem recebe
	/// `aged_out` e MORRE -- a unica morte que nem as Super Esferas desfazem.
	///
	/// Portar o multiplicador sem portar a divida transformaria o desejo mais caro do jogo num presente.
	/// Por isso as duas metades saem daqui juntas, e a bancada exige as duas.
	/// ======================================================================================
	///
	/// O PARAMETRO `quem` EXISTE POR CAUSA DO PROCURADOR: no Super Shenron o desejo cai no BENEFICIARIO
	/// e nao em quem falou (`sw_strongest_wish(alvo)`, `ProceduralSpace.dm:1637`), e um metodo que
	/// assumisse "quem pediu" nao teria como servir aos dois.
	/// </summary>
	private bool DesejoSupremo(ServerPlayer pl, SetDeEsferas? s, ServerPlayer quem)
	{
		double melhor = 0;

		// `for(var/mob/M in mob_list)` (:105-106) -- **players E NPCs**, e nao so gente. E de proposito:
		// o titulo e "o mais forte do universo", e um chefe de saga conta.
		foreach (ServerPlayer o in _players.Values)
			if (o.Ficha.BP > melhor) melhor = o.Ficha.BP;

		// `best = max(best, TopBP)` (:107) -- o teto HISTORICO dos jogadores. Sem ele, matar todo mundo
		// antes de pedir baratearia o desejo.
		melhor = Math.Max(melhor, Jandirus.Core.Stats.GainKnobs.TopBP);

		double antes = quem.Ficha.BP;
		quem.Ficha.BP = melhor * Desejos.MultiplicadorDoSupremo;
		quem.Ficha.sw_doom_year = TempoDoMundo + Esferas.SegundosDe(Desejos.AnosDoSupremo);
		quem.Ficha.Statify();
		AplicarPoderes(quem);
		MandarFicha(quem);
		Persistir(quem);

		string dragao = s?.NomeDoDragao ?? "SUPER SHENLONG";
		AnunciarDesejo($"{quem.NomeVisto} trocou a própria VIDA por poder absoluto -- o ser mais forte do "
					 + $"universo caminha entre nós... por um ano. ({dragao})");
		// O NUMERO SO PRA QUEM TEM SCOUTER, como no desejo de poder -- ver `PoderNaFrase`.
		string poder = Jandirus.Core.Stats.PoderNaFrase.EmNumero(ScouterMostra(quem, quem, quem.Ficha.BP))
			? $"{quem.Ficha.BP:N0}"
			: $"você está {Jandirus.Core.Stats.PoderNaFrase.QuantoMaisForte(antes, quem.Ficha.BP)}";
		Avisar(quem, $"o poder absoluto queima nas suas veias: {poder}. O seu corpo tem "
				   + $"{Esferas.SegundosDe(Desejos.AnosDoSupremo) / 3600.0:0.#} h reais antes de cobrar "
				   + "o preço -- e dessa morte NÃO há retorno, apenas reencarnação.");
		if (quem != pl) Avisar(pl, $"{NomeNoConvite(pl, quem)} aceitou o preço.");   // (2026-12-24, o pedido 484) o nome da oferta

		GD.Print($"[esferas] {quem.Name} recebeu o Strongest in the Universe (BP {quem.Ficha.BP:N0}, "
			   + $"vence em {quem.Ficha.sw_doom_year:0})");
		return true;
	}

	/// <summary>
	/// "Saiyan Body" -- `WishTable.dm:181-197` + `proc/kai_take_saiyan_body` (:58-99). O desejo do Zamasu.
	///
	/// (2026-12-07, o pedido 307) SO O SUPER SHENRON O CONCEDE (`sdb_corpo_saiyajin`, `ProceduralSpace.dm:1619-1630`): o dono tirou a versao
	/// do Shenron comum da tabela -- *"Pedido do corpo de saiyajin deveria ser exclusivo das super esferas"*. Por isso o dragao do anuncio e
	/// sempre o Super, e nao ha set pra receber.
	///
	/// ============================ ELE E A UNICA PORTA DE UMA ESCADA INTEIRA QUE ESTAVA ORFA ============================
	/// O port ja tinha a linha Rose completa (`rose_ssg`, `rose`, `rose2`, ...) em `Core/Forms/Formas.cs`,
	/// toda ela gateada por `PedeClasseUmaDe = [ClasseRose]`, com `ClasseRose = "Kaio"` -- e a classe
	/// "Kaio" ja estava no `races.json` do Saiyajin, com bloco de stats proprio. **Nada neste port
	/// escrevia `Class = "Kaio"`.** A escada inteira era inalcancavel: dado extraido sem consumidor, o
	/// defeito que este repo pagou oito vezes.
	///
	/// Este desejo e o consumidor. E o mesmo papel que ele tem no original -- `kai_take_saiyan_body` e o
	/// unico lugar do DM que poe alguem na classe Kaio.
	/// ============================================================================================================
	///
	/// ============================ `godki_mod = 1.5` NAO TEM PORTE, E ELE NAO FAZ FALTA ============================
	/// A linha :90 do DM sobe o `godki_mod` pra 1.5 porque **la** o Rose e decidido por esse numero
	/// (`SaiyanObjects.dm:13-16`, o ramo `if(container.godki_mod > 1)`). **Aqui o Rose e decidido pela
	/// CLASSE**, e `Formas.cs:4111-4113` ja registra essa divergencia por escrito: *"Rose nao e uma
	/// forma a mais -- e a variante da classe"*. Portar o campo seria criar um segundo eixo pra mesma
	/// pergunta, e o primeiro a divergir seria o que ninguem lembrasse de escrever.
	/// ========================================================================================================
	/// </summary>
	private bool DesejoDeCorpoSaiyajin(ServerPlayer pl, string nome)
	{
		if (!EhKaioshinDoCorpo(pl))
		{ Avisar(pl, "o dragão não reconhece em você o direito divino a este desejo."); return false; }

		ServerPlayer? molde = EscolherAlvo(pl, SaiyajinsDeMolde(pl), nome, "de qual Saiyajin", "");
		if (molde == null) return false;

		VestirCorpoSaiyajin(pl, molde);

		AnunciarDesejo($"O céu range... {pl.NomeVisto} vestiu a carne de um mortal: o corpo de {molde.NomeVisto} "
					 + $"agora é DELE. ({SetDoSuper.NomeDoDragao})");
		// (2026-12-08, o pedido 327) a classe com o nome que o dono deu, e o ki divino continua dele (`DespertarDivino.KiDivinoEmUso`)
		Avisar(pl, "o corpo é seu. Você é um Saiyajin de classe SAIYAN KAI: o ki divino continua seu, e tinge as suas "
				 + "formas de ROSE em vez de azul.");
		Avisar(molde, $"um arrepio percorre a sua espinha... {pl.NomeVisto} agora veste um corpo IGUAL ao seu.");
		return true;
	}

	/// <summary>`S.Race == "Saiyan" || S.Race == "Legendary Saiyan" || S.Parent_Race == "Saiyan"` (:188).</summary>
	private static bool EhSaiyajin(ServerPlayer o) =>
		string.Equals(o.Race, "Saiyan", StringComparison.OrdinalIgnoreCase)
		|| string.Equals(o.Race, "Legendary Saiyan", StringComparison.OrdinalIgnoreCase)
		|| string.Equals(o.Ficha.ParentRace, "Saiyan", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// **A TROCA DE CORPO**, linha a linha do `kai_take_saiyan_body` (`WishTable.dm:58-99`).
	///
	/// O QUE MUDA: raca, raca-mae, linhagem (herdada do molde -- Primal continua Primal), classe,
	/// genoma+stats, aparencia, genero, BP e a idade.
	/// O QUE NAO MUDA, e o DM diz isso por escrito no cabecalho (:47-51): **skills, nome e cargo**. Ele
	/// continua sendo o Kaioshin -- e e isso que faz o desejo ser assustador em vez de so forte.
	/// </summary>
	private void VestirCorpoSaiyajin(ServerPlayer k, ServerPlayer molde)
	{
		// ---- o genoma NOVO, de Saiyajin, com a classe CRAVADA (o `StatRace("Saiyan",1)` do DM) ----
		// `classeForcada` existe exatamente pra isto e o comentario do `Birth.Nascer` ja explica o
		// paralelo: o original tambem crava a classe ANTES do `StatRace` *"so the stat procs skip the
		// input() class roll"*. Sem cravar, o dragao sortearia a classe e o Rose seria sorte.
		string linhagem = molde.Ficha.SaiyanLineage.Length > 0 ? molde.Ficha.SaiyanLineage : "Saiyan";

		if (_racas != null)
		{
			Jandirus.Core.Stats.Fighter novo = Jandirus.Core.Races.Birth.Nascer(
				_racas, "Saiyan", linhagem, new Random(), k.Name,
				classeForcada: Jandirus.Core.Forms.Catalogo.ClasseRose);

			// ENXERTO, e nao substituicao: a ficha do Kaioshin carrega marcos gastos, maestrias, cargo,
			// `godtongue`, `aged_out` e a divida do supremo -- trocar o objeto inteiro apagaria a alma
			// junto com o corpo, que e o oposto do que o desejo faz.
			EnxertarCorpo(k.Ficha, novo);
		}
		else GD.PushWarning("[esferas] corpo saiyajin sem catalogo de racas -- stats nao foram refeitos");

		k.Ficha.Race = "Saiyan";
		k.Ficha.ParentRace = "Saiyan";
		k.Ficha.SaiyanLineage = linhagem;
		k.Ficha.Class = Jandirus.Core.Forms.Catalogo.ClasseRose;
		k.Race = "Saiyan";
		k.Class = Jandirus.Core.Forms.Catalogo.ClasseRose;
		k.Linhagem = linhagem;

		// ---- a carne: aparencia e genero (`K.icon = newicon`, o cabelo e `K.gender = T.gender`) ----
		// A ROUPA NAO VAI JUNTO, e o DM tambem nao a leva: ele copia `oicon` (o corpo BASE, nunca o
		// transformado), o cabelo e o genero. Roupa e do Kaioshin, e ele continua sendo ele.
		// (2026-12-24, o pedido 484) o corpo que se ve: com o molde num corpo tomado, saia a cara do Neo Tuffle que estava dentro
		Jandirus.Core.Appearance.Appearance nova = VisualDoCorpo(molde).Copiar();
		nova.Roupa = k.Visual.Roupa;
		k.Visual = nova;
		k.Genero = GeneroDoCorpo(molde);

		// ---- o poder e a idade ----
		k.Ficha.BP = molde.Ficha.BP;

		// `K.Age = min(K.Age, 25)` (:91-92) -- e o comentario do DM explica: *"um Kai de seculos num
		// corpo Saiyajin (vida ~120) morreria de velhice na hora"*. Neste port isso e literal: a
		// velhice (`Envelhecimento.ChegouAoFimDaVida`) compara a idade com o auge DA RACA, e o auge do Kai e outro.
		int idade = Math.Min(k.Idade, (int)Jandirus.Core.Races.Envelhecimento.IdadeAdulta);
		if (idade < k.Idade) k.MesesDaIdade = 0;   // (2026-10-17) cortada no teto, a idade fica redonda, como o `min()` do DM
		DarAIdade(k, idade);
		k.Ficha.Idade = idade;

		k.Ficha.Statify();
		k.Ficha.Ki = k.Ficha.MaxKi;
		AplicarPoderes(k);
		MandarFicha(k);
		k.SigAtributos = "";
		TrocarAparencias(k);
		Persistir(k);

		GD.Print($"[esferas] {k.Name} vestiu o corpo de {molde.Name}: Saiyajin/{k.Class}, "
			   + $"linhagem {linhagem}, BP {k.Ficha.BP:N0} -- a escada ROSE abriu");
	}

	/// <summary>
	/// COPIA DO CORPO NOVO **so o que e do corpo**: os stats de raca/classe e o genoma.
	///
	/// A lista e explicita e nao um `MemberwiseClone` de proposito -- um clone levaria junto vida,
	/// nocaute, buffs de forma, a divida do supremo e o `godtongue`, e o desejo nao troca a alma.
	/// </summary>
	private static void EnxertarCorpo(Jandirus.Core.Stats.Fighter velho, Jandirus.Core.Stats.Fighter novo)
	{
		velho.Genoma = novo.Genoma;
		velho.physoff = novo.physoff;
		velho.physdef = novo.physdef;
		velho.kioff = novo.kioff;
		velho.kidef = novo.kidef;
		velho.kiskill = novo.kiskill;
		velho.technique = novo.technique;
		velho.speed = novo.speed;
		velho.magiskill = novo.magiskill;
		velho.KiMod = novo.KiMod;
		velho.BPMod = novo.BPMod;
		velho.basekiregen = novo.basekiregen;
		velho.baseAnger = novo.baseAnger;
		velho.UPMod = novo.UPMod;
		velho.TrainMod = novo.TrainMod;
		velho.MedMod = novo.MedMod;
		velho.SparMod = novo.SparMod;
		velho.GravMod = novo.GravMod;
	}

	// =====================================================================
	// ESCOLHER ALVO
	// =====================================================================
	// ============================ AS LISTAS SAO DE QUEM CONCEDE **E** DE QUEM OFERECE ============================
	// Cada lista abaixo e, ao mesmo tempo, a que o EFEITO aceita (`EscolherAlvo` so acha quem esta nela) e a
	// que o MENU DO DRAGAO desenha na segunda etapa ("Pra quem?", `GameServer.MenuDoDragao.cs`). Uma funcao
	// pras duas pontas: a janela nunca oferece um nome que o desejo recusaria, nem esconde um que ele
	// aceitaria -- e a bancada `--menudodragaoteste` cobra as duas metades.
	// ==========================================================================================================

	/// <summary>
	/// OS VIVOS QUE UM DESEJO ALCANCA -- quem "rejuvenescer outro" e "matar" aceitam.
	///
	/// O RECORTE E O ALCANCE DO DRAGAO, e nao o mundo: o original varre `for(var/mob/M)` inteiro, o que faz
	/// de "rejuvenescer" e "matar" armas de alcance global sem que a vitima saiba que ha um dragao no mundo.
	/// Quem esta diante do dragao pelo menos ve o ceu escurecer.
	/// </summary>
	private List<ServerPlayer> VivosAoAlcanceDoDragao(ServerPlayer pl) =>
		[.. Pessoas.Where(o => o != pl && !o.Ficha.dead && !HospedeEscondido(o)
			&& o.Zone.Hash == pl.Zone.Hash
			&& Math.Abs(o.Pos.X - pl.Pos.X) <= Esferas.AlcanceDaInvocacao
			&& Math.Abs(o.Pos.Y - pl.Pos.Y) <= Esferas.AlcanceDaInvocacao)];

	/// <summary>O fecho da frase de quem nao achou ninguem ao alcance.</summary>
	private const string RodapeDoAlcance = " (ele precisa estar ao alcance do dragão)";

	/// <summary>
	/// OS MORTOS QUE UM DESEJO TRAZ DE VOLTA -- `for(var/mob/M) if(M.dead)` (:220-224), **pulando quem morreu
	/// de VELHICE**. E a lista do Shenron, do Revive-All e do Super Shenron (`ProceduralSpace.dm:1609`).
	///
	/// O mundo INTEIRO aqui, e nao o alcance: um morto esta no Outro Mundo por definicao, e exigir que ele
	/// esteja ao lado tornaria o desejo impossivel. E o DM faz o mesmo.
	/// </summary>
	private List<ServerPlayer> MortosQueVoltam() =>
		[.. Pessoas.Where(o => o.Ficha.dead && !o.Ficha.aged_out)];

	/// <summary>
	/// OS SAIYAJINS QUE SERVEM DE MOLDE ao desejo do Zamasu. O mundo inteiro, como no DM (`player_list`, :186):
	/// ali o desejo nao fere ninguem -- o molde continua inteiro. (2026-12-24, o pedido 484) Quem imita outra raca fica de fora: a lista de Saiyajins
	/// com um Namekuseijin dizia que ele e outro.
	/// </summary>
	private List<ServerPlayer> SaiyajinsDeMolde(ServerPlayer pl) =>
		[.. Pessoas.Where(o => o != pl && !o.Ficha.dead && EhSaiyajin(o) && !HospedeEscondido(o) && o.NomeDaCarona.Length == 0
							   && (DisfarceDe(o)?.Raca is null or "Saiyan" or "Legendary Saiyan"
								   || (o.CorpoDaPosse != null && string.Equals(o.Ficha.ParentRace, "Saiyan", StringComparison.OrdinalIgnoreCase))))];

	/// <summary>
	/// OS MUNDOS QUE "CURAR UM PLANETA" PODE TRAZER DE VOLTA: os mortos do livro (`planetas-mortos.json`), com
	/// a chave (a identidade), o nome (o que se le) e a zona.
	/// </summary>
	private List<(string Chave, string Nome, ZoneKey Zona)> MundosMortos()
	{
		List<(string Chave, string Nome, ZoneKey Zona)> mortos = [];
		foreach (Jandirus.Core.World.EstadoDaMorte e in _mortos.Todos)
		{
			if (!Jandirus.Core.World.MortePlanetaria.EstaMorto(e.Fase)) continue;
			if (!ChaveDePlaneta.Ler(e.Chave, e.Nome, out ChaveDePlaneta c)) continue;
			mortos.Add((e.Chave, e.Nome, c.PreFeito ? ZoneKey.Premade(c.Nome) : ZoneKey.Procedural(c.Nome, c.Seed)));
		}
		return mortos;
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--menudodragaoteste`): o alvo de um desejo e aceito pelo id mesmo estando FORA
	/// da lista de quem o desejo alcanca -- o cliente escolheria qualquer corpo do mundo. Falso em jogo, sempre.
	/// </summary>
	internal bool AlvoForaDaListaDeTeste;

	/// <summary>
	/// ACHA NA LISTA o que a janela (ou quem digita o verbo) mandou. `#57` e o ID de sessao -- e o que a janela
	/// manda, porque nome se repete e a lista dela ja tem o id de cada um. Qualquer outra coisa e o NOME, sem
	/// distinguir maiusculas, e o empate entre dois iguais fica com o primeiro.
	///
	/// SO ACHA QUEM ESTA NA LISTA: o id que a janela devolve e conferido contra a mesma lista que a montou, e um
	/// cliente mexido que mande o id de outro corpo qualquer leva "nao esta na lista".
	/// </summary>
	private static ServerPlayer? AcharNaLista(List<ServerPlayer> cands, string texto)
	{
		texto = texto.Trim();
		if (texto.Length > 1 && texto[0] == '#' && int.TryParse(texto.AsSpan(1), out int id))
			return cands.Find(o => o.Id == id);
		return cands.Find(o => AtendePor(o, texto));   // (2026-12-24, o pedido 484) o nome que a lista mostrou
	}

	/// <summary>Sem nome, lista; com nome (ou `#id`), acha. Um lugar so, pras tres perguntas de alvo.</summary>
	private ServerPlayer? EscolherAlvo(ServerPlayer pl, List<ServerPlayer> cands, string nome,
									   string pergunta, string rodape)
	{
		if (AlvoForaDaListaDeTeste) cands = [.. _players.Values];

		if (cands.Count == 0)
		{ Avisar(pl, $"não há ninguém que sirva{rodape}. Nenhum pedido foi gasto."); return null; }

		if (nome.Length == 0)
		{
			Avisar(pl, $"{pergunta}? {string.Join(", ", cands.Select(o => o.NomeVisto))}{rodape}");
			return null;
		}

		ServerPlayer? achado = AcharNaLista(cands, nome);
		if (achado == null)
			// O `#id` e detalhe da janela, e nao coisa que o jogador leia: quem escolheu um nome na lista e
			// perdeu a vez (ele saiu do alcance, voltou a vida) le isso, e nao um numero.
			Avisar(pl, nome.StartsWith('#')
				? $"quem você escolheu não está mais na lista{rodape}. Nenhum pedido foi gasto."
				: $"'{nome}' não está na lista. Nenhum pedido foi gasto.");
		// (2026-11-01, o pedido 212) nem o desejo pra um personagem da mesma conexao (reviver, matar, o molde): nenhum pedido e gasto
		if (RecusaPeloMesmoIp(pl, achado)) return null;
		return achado;
	}

	// =====================================================================
	// A DIVIDA DO SUPREMO
	// =====================================================================
	/// <summary>
	/// **A COBRANCA DO "MAIS FORTE DO UNIVERSO"** -- `Aging.dm:114-122`.
	///
	/// ============================ ELA PASSA POR CIMA DE TUDO, E O DM DIZ ISSO ============================
	/// O bloco do original roda **antes** de qualquer guarda de nao-envelhecer (o comentario da :114 e
	/// explicito), entao imortal, vampiro e Deus da Destruicao morrem igual no vencimento. Aqui ele e
	/// conferido no mesmo lugar em que a velhice natural ja e -- e ANTES dela, pela mesma razao.
	///
	/// `aged_out = 1` **antes** da morte, como na velhice natural: e o `AoMorrer` que arma o prazo e a
	/// viagem pro Outro Mundo, e marcar depois deixaria esse gancho rodar sem saber que esta e a morte
	/// que nao tem volta.
	/// ================================================================================================
	/// </summary>
	/// <returns>Verdadeiro se ele morreu agora.</returns>
	private bool ConferirDividaDoSupremo(ServerPlayer pl)
	{
		if (pl.Ficha.sw_doom_year <= 0 || pl.Ficha.dead) return false;
		if (TempoDoMundo < pl.Ficha.sw_doom_year) return false;

		pl.Ficha.sw_doom_year = 0;   // a divida se paga uma vez
		pl.Ficha.aged_out = true;

		pl.Combate?.Morrer(ignorarSeguro: true);
		MandarFicha(pl);
		Persistir(pl);

		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash))
			Avisar(o, o == pl
				? "o poder emprestado consome você por completo -- o prazo do desejo venceu."
				: $"o corpo de {pl.NomeVisto} se desfaz: o preço do desejo venceu.");

		AnunciarDesejo($"O prazo cobrou {pl.NomeVisto}. O ser mais forte do universo não existe mais.");
		GD.Print($"[esferas] {pl.Name} morreu pela divida do Strongest in the Universe");
		return true;
	}

	// =====================================================================
	// A LINGUA -- as bocas que a LIGAM (2026-12-07, o pedido 306)
	// =====================================================================
	/// <summary>
	/// **REAVALIA A LINGUA DOS DEUSES** e avisa quem acabou de aprender.
	///
	/// ============================ DOIS CHAMADORES, E OS DOIS SAO OBRIGATORIOS ============================
	/// O DM chama `godtongue_check()` em quatro pontos, e dois deles sao os que importam:
	/// **`RankAssign.dm:144`** (o instante em que se ganha um cargo) e a cadeia do **login**
	/// (`ProceduralSpace.dm:1464`). Ligar so um e a armadilha nomeada: com so o login, um Kaio recem-
	/// coroado teria que deslogar pra falar; com so a coroacao, ninguem de sangue Kai/Demigod aprenderia
	/// nunca (eles nao passam por cargo nenhum).
	///
	/// (2026-12-07, o pedido 306) E UM TERCEIRO CHAMADOR, que o DM nao tem: a fala que COMPLETA a lingua dos Deuses de quem a aprende
	/// ouvindo (`Mandar`, `GameServer.Chat.cs`). O eixo e o terceiro do `Reavaliar` (a lingua aprendida inteira); este chamador e pra que a
	/// marca e a frase cheguem NA HORA, e nao so no proximo login ou no proximo chamado do dragao.
	///
	/// **E ELA SO LIGA.** Ver `LinguaDosDeuses.Reavaliar`: nao existe caminho que apague o campo.
	/// ================================================================================================
	/// </summary>
	private void ConferirALingua(ServerPlayer pl)
	{
		ConferirTodasAsLinguas(pl);   // (2026-10-29, o pedido 170) os cargos divinos falam TODAS as linguas -- `GameServer.Linguas.cs`
		if (pl.Ficha.godtongue) return;

		if (!LinguaDosDeuses.Reavaliar(false, CargoDe(pl.Conta), pl.Race, pl.Ficha.ParentRace, LinguaDosDeuses.Aprendida(pl.Ficha))) return;

		pl.Ficha.godtongue = true;
		Persistir(pl);
		Avisar(pl, LinguaDosDeuses.FraseAoAprender);
		GD.Print($"[server] {pl.Name} aprendeu a Lingua dos Deuses "
			   + $"(cargo '{CargoDe(pl.Conta)}', raca {pl.Race}/{pl.Ficha.ParentRace})");
	}

	// =====================================================================
	// REDE
	// =====================================================================
	/// <summary>Uma linha pra todo mundo. Mesmo canal do `AnunciarNoMundo`; a escuta e da bancada.</summary>
	private void AnunciarDesejo(string texto)
	{
		if (texto.Length == 0) return;
		EscutaDosDesejos?.Add(texto);
		AnunciarNoMundo(texto);
	}
}
