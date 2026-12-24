using Godot;
using Jandirus.Core.Forms;
using Jandirus.Core.Skills;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

/// <summary>
/// LOTE G4 -- UTILITARIAS, ESTADO E MUNDO.
///
/// As sete daqui nao tem nada em comum no EFEITO (uma manda recado, outra ressuscita, outra
/// desfaz o tempo), e tem tudo em comum na FORMA: nenhuma causa dano. Sao as tecnicas que mexem
/// no ESTADO do personagem ou no LUGAR onde ele esta, e por isso nenhuma delas usa o alicerce de
/// buff -- nao ha stat somado pra desfazer depois. O que elas usam do alicerce e a disciplina
/// dele: guardar o que foi aplicado (o ponto do Chrono Trigger guarda o corpo INTEIRO de antes,
/// nao uma diferenca a recalcular) e nunca deixar um efeito sobreviver ao corpo.
///
/// QUATRO DELAS NAO SAO TECNICA, SAO MENU (Telepathy, RiftTeleport, DirectSSJ, Magic_Words). No DM
/// isso e resolvido com `input()` -- uma caixa modal que trava o jogo do jogador ate ele
/// responder. Aqui nao ha modal no servidor: o id VAZIO abre uma janela de escolha no cliente, e o
/// clique volta como id com `:argumento`, que executa a escolha. Duas viagens em vez de uma, e
/// nenhum jogador parado esperando caixa. (2026-12-07, o pedido 312) Ate aqui o id vazio listava no
/// chat e mandava DIGITAR o `:argumento` -- e o chat do port nao digita verbo. O dono: "Telepathy e
/// outras skills como na imagem n estao funcionando como deveriam". Ver `GameServer.EscolhaDeTecnica.cs`.
/// </summary>
public partial class GameServer
{
	// =====================================================================
	// O QUE E "DO LADO"
	// =====================================================================
	/// <summary>
	/// `view(1)` / `oview(1)` do BYOND -- a caixa 3x3 em volta de quem usa.
	///
	/// A DIAGONAL E O MOTIVO DO 1,5. No BYOND a caixa pega os oito vizinhos, e o vizinho
	/// diagonal fica a raiz de 2 (~1,41) tiles de distancia. Cortar em 1 tile redondo faria a
	/// tecnica recusar justamente quem esta encostado na diagonal -- o jogador veria o corpo
	/// colado no dele e ouviria "ninguem por perto".
	/// </summary>
	private const float RaioDeUmTileG4 = 1.5f * ZoneCollision.TileSize;

	private readonly Dictionary<int, long> _prontoTelepatiaG4 = [];
	private readonly Dictionary<int, long> _prontoSuccaoG4 = [];

	/// <summary>O ponto cravado no tempo. Nulo = nao ha ponto (ver Chrono Trigger).</summary>
	private readonly Dictionary<int, PontoCronoG4> _pontoCronoG4 = [];

	/// <summary>As dez frases gravadas de cada um (Magic Words).</summary>
	private readonly Dictionary<int, string[]> _frasesG4 = [];

	/// <summary>
	/// O ESTADO CONGELADO de um corpo, do jeito que o `obj/Chronoic_Point` do DM guarda.
	///
	/// Guardar o ESTADO e nao a DIFERENCA e a mesma regra do <see cref="BuffAtivo"/>: se o ponto
	/// guardasse "voce estava com 30 de vida a mais", reverter depois de ficar mais forte (mais
	/// vida maxima, mais Ki maximo) devolveria um corpo que nunca existiu.
	/// </summary>
	private sealed class PontoCronoG4
	{
		public double Hp, Ki, Stamina;
		public bool Morto;
		public int Idade;
		public ZoneKey Zona;
		public Vec2 Pos;
		public long CravadoEm;
	}

	// =====================================================================
	// REGISTRO
	// =====================================================================
	private void RegistrarTecnicasG4()
	{
		// AS DEZ FRASES NAO TEM DESCRITOR DE PROPOSITO. `Tecnicas.Portadas` contra
		// `Tecnicas.Total` e a medida honesta de quanto do jogo antigo ja foi trazido -- somar dez
		// atalhos de fala ali inflaria o numero em dez sem portar tecnica nenhuma. Elas sao
		// tratadas no despacho e pertencem a quem sabe Magic_Words.

		IniciarLote("G4");
		Vivo("Telepathy", TelepatiaG4);
		Vivo("Revive", RessuscitarG4);
		Vivo("RiftTeleport", RasgoDimensionalG4);
		Vivo("Chrono_Trigger", GatilhoCronicoG4);
		Vivo("Life_Suck", SugarVidaG4);
		Vivo("DirectSSJ", FormaDiretaG4);
		Vivo("Magic_Words", PalavrasMagicasG4);
		// AS FRASES PERTENCEM AO MENU QUE AS GRAVOU. No DM elas sao verbs criados na hora pelo
		// `reinitialize_words()`; aqui nao ha verb pra criar, entao quem destrava `Phrase_N` e a
		// propria Magic_Words -- e por isso o gate delas e o dela.
		VivoPorPrefixo("Phrase_", gate: "Magic_Words", DizerFraseG4);
	}

	// =====================================================================
	// TELEPATHY -- Communication.dm:49
	// =====================================================================
	/// <summary>
	/// FALA NA MENTE, SEM DISTANCIA. E a unica coisa no jogo que atravessa planeta sem gastar
	/// nada: no DM o verb e `mob/keyable/verb/Telepathy(mob/M in player_list)` -- a lista de
	/// TODOS os jogadores, sem `view()` nenhum em volta.
	///
	/// OS TRES QUE NAO DA PRA ALCANCAR sao literais do DM: quem esta escondido (`isconcealed`),
	/// quem e Android e quem tem `expressedBP <= 5`. Os tres tem a mesma justificativa dentro da
	/// ficcao -- a telepatia procura ENERGIA, e nesses tres casos nao ha energia pra achar. Por
	/// isso a recusa e uma so ("nao acho a energia") e nao tres mensagens diferentes: dizer
	/// "aquele ali e Android" seria a tecnica entregando informacao que ela nao deveria ter.
	///
	/// FICOU DE FORA: o `seetelepathy`, que no DM e uma chave nas Configuracoes (Settings.dm:212)
	/// pra recusar telepatia. O padrao dele e LIGADO (Communication.dm:17), entao tratar todo
	/// mundo como receptivo e o comportamento de todo jogador que nunca mexeu na opcao. Quando o
	/// port tiver tela de configuracoes, o teste entra aqui.
	/// </summary>
	private void TelepatiaG4(ServerPlayer pl, string arg)
	{
		// (2026-10-16) O MORTO DE PE FALA NA MENTE como o vivo (o DM nao tem trava de morto aqui, `Communication.dm`); so o cadaver nao.
		if (CaidoPelaMorte(pl)) { Avisar(pl, "sua mente está longe demais do mundo dos vivos."); return; }

		if (arg.Length == 0) { ListarMentesG4(pl); return; }

		// "<nome>" ou "<nome>:<mensagem>" -- a mensagem fica INTEIRA, dois-pontos inclusive
		int corte = arg.IndexOf(':');
		string nome = (corte < 0 ? arg : arg[..corte]).Trim();
		string texto = corte < 0 ? "" : arg[(corte + 1)..].Trim();

		ServerPlayer? alvo = null;
		// (2026-12-07, o pedido 312) `#id` e o botao da janela: so vale quem a lista mostraria, e a recusa e uma so, SEM NOME -- senao
		// um cliente mexido varreria os ids e leria o nome de quem se esconde. O nome digitado continua valendo como antes.
		if (IdDoPedido(nome) is { } id)
		{
			if (!_players.TryGetValue(id, out alvo) || !MenteAoAlcanceG4(pl, alvo)) { Avisar(pl, "não acho essa mente agora."); return; }
		}
		else
			foreach (ServerPlayer o in _players.Values)
				if (AtendePor(o, nome) || EhOOutroLado(pl, o) && string.Equals(o.Name, nome, StringComparison.OrdinalIgnoreCase)) { alvo = o; break; }

		if (alvo == null) { Avisar(pl, $"não ha ninguém chamado '{nome}' no mundo agora."); return; }
		if (alvo == pl) { Avisar(pl, "você ja sabe o que está pensando."); return; }
		if (RecusaPeloMesmoIp(pl, alvo)) return;   // (2026-11-01, o pedido 212) -- ver `GameServer.MesmoIp.cs`
		if (!AchoAEnergia(pl, alvo)) { Avisar(pl, $"não consigo achar a energia de {NomePra(pl, alvo)}!"); return; }   // (2026-10-18) e o ki divino

		if (texto.Length == 0)
		{
			// (2026-12-07, o pedido 312) a janela DIRETA: a caixa da mensagem abre sem a lista
			string aviso = string.Format("e o que você quer dizer a {0}? Escreva na janela de Telepatia.", NomePra(pl, alvo));
			MandarEscolhaDeTecnica(pl, EscolhaDaTelepatiaG4(pl, [alvo], direta: true), aviso);
			return;
		}

		// (2026-12-07, o pedido 312) O CALADO PELO ADMIN NAO FALA NA MENTE: a janela deu caminho de clique a esta mensagem, e a regra
		// dela e a da fala (o `case C2S.Chat` recusa o calado com a mesma frase).
		if (EstaCalado(pl)) { Avisar(pl, "você está silenciado."); return; }   // o calado nao fala na mente

		// A FREADA E A MESMA DA FALA, e de proposito: `MsEntreFalas` ja e a decisao deste port
		// sobre quanto texto uma pessoa pode empurrar por segundo. O DM nao tem freada nenhuma
		// aqui -- e sem ela a telepatia seria o canal mais barato do jogo pra inundar alguem,
		// porque alcanca o mundo inteiro e nao custa Ki.
		if (EmEspera(pl, _prontoTelepatiaG4, "sua mente ainda está formando o pensamento anterior")) return;
		_prontoTelepatiaG4[pl.Id] = NowMs() + MsEntreFalas;

		if (texto.Length > Protocol.MaxFala) texto = texto[..Protocol.MaxFala];
		texto = texto.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Trim();
		if (texto.Length == 0) { Avisar(pl, "não havia pensamento nenhum ali."); return; }

		Avisar(alvo, $"{NomePra(alvo, pl)} diz na sua mente, '{texto}'");
		// (2026-12-24, o pedido 484) DUAS MENTES NUM CORPO SO: quem vai de carona nao esta na lista de ninguem, e ouve o que se diz a fusao
		if (FusaoDe(alvo.Id) is { } fundida && fundida.Dono == alvo && fundida.Passageiro != pl)
			Avisar(fundida.Passageiro, $"{pl.NomeVisto} diz na sua mente, '{texto}'");
		Avisar(pl, $"você diz na mente de {NomePra(pl, alvo)}, '{texto}'");
		GD.Print($"[server] telepatia: {pl.Name} -> {alvo.Name}");
	}

	/// <summary>
	/// Os tres testes de `Communication.dm:53`, num lugar so. O piso dos 5 e medido SEM a barra de poder (regra do
	/// dono de 2026-10-12, <see cref="TemEnergiaQueSeSente"/>): quem se segura continua achavel; quem RELAXA expressa
	/// a constante 5 e some por ele.
	/// (2026-10-19) A raca "Android" e a letra do DM; o `AndroideSemKi` soma o que ela nao acha -- o androide NPC da saga do Cell, que nasce
	/// "Human" pelo molde (o dono: *"androides nem deveriam aparecer no sense ou scouter por serem androides"*).
	/// </summary>
	private static bool AchoAEnergiaG4(ServerPlayer m) =>
		!m.Ficha.isconcealed && m.Race != "Android" && !AndroideSemKi(m) && TemEnergiaQueSeSente(m);

	/// <summary>
	/// QUEM A TELEPATIA ALCANCA: outro jogador cuja energia eu acho. NPC nao tem mente pra alcancar -- e nem o clone nem o boneco do
	/// corpo largado, que sao ECOS de uma mente que ja esta na lista. O crivo e o do `Core` (ver `Gente.EhJogador`). (2026-12-07, o
	/// pedido 312) E o crivo da lista E do `#id` do botao; o corpo de palco da bancada conta pela `MentesDoPalcoDeTeste` (nula em jogo).
	/// </summary>
	private bool MenteAoAlcanceG4(ServerPlayer pl, ServerPlayer o) =>
		o != pl && (EhJogador(o) || MentesDoPalcoDeTeste?.Contains(o.Id) == true) && AchoAEnergia(pl, o)
		&& (o.NomeDaCarona.Length == 0 || EhOOutroLado(pl, o));

	/// <summary>(2026-12-24, o pedido 484) Os dois estao na MESMA fusao? Um sabe quem o outro e: entre eles vale o nome de verdade.</summary>
	private bool EhOOutroLado(ServerPlayer pl, ServerPlayer o) => o != pl && FusaoDe(pl.Id) is { } f && (f.Dono == o || f.Passageiro == o);

	/// <summary>(2026-12-24, o pedido 484) O nome de <paramref name="o"/> pra <paramref name="quemLe"/>: o que se ve -- menos pra outra metade da fusao.</summary>
	private string NomePra(ServerPlayer quemLe, ServerPlayer o) => EhOOutroLado(quemLe, o) ? o.Name : o.NomeVisto;

	/// <summary>
	/// (2026-12-24, o pedido 484) O CONVITE ACABA COM O NOME COM QUE COMECOU. A resposta pode vir de longe e um minuto depois: com o nome da hora, "Goku
	/// recusou" contava a quem convidou "Baby" em que corpo ele entrou. Toda oferta anota aqui, e toda resposta le de <see cref="NomeNoConvite"/>.
	/// </summary>
	/// <param name="nome">O nome do convidado, quando a oferta o disse de outro jeito (o cartao do aluno).</param>
	private static void AnotarOsNomes(ServerPlayer quem, ServerPlayer convidado, string? nome = null) =>
		(quem.NomesDeConvite[convidado.Assinatura], convidado.NomesDeConvite[quem.Assinatura]) = (nome ?? convidado.NomeVisto, quem.NomeVisto);

	private static string NomeNoConvite(ServerPlayer quemLe, ServerPlayer o) =>
		o.Assinatura.Length > 0 && quemLe.NomesDeConvite.TryGetValue(o.Assinatura, out string? nome) ? nome : o.NomeVisto;

	private void ListarMentesG4(ServerPlayer pl)
	{
		var achados = new List<ServerPlayer>();
		foreach (ServerPlayer o in _players.Values)
			if (MenteAoAlcanceG4(pl, o)) achados.Add(o);

		if (achados.Count == 0) { Avisar(pl, "você estende a mente e não acha ninguém."); return; }

		achados.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(NomePra(pl, a), NomePra(pl, b)));
		Avisar(pl, $"você alcanca {achados.Count} {(achados.Count == 1 ? "mente" : "mentes")}: {string.Join(", ", achados.Select(o => NomePra(pl, o)))}");
		MandarEscolhaDeTecnica(pl, EscolhaDaTelepatiaG4(pl, achados, direta: false));
	}

	/// <summary>
	/// (2026-12-07, o pedido 312) A JANELA DA TELEPATIA: uma opcao por mente (o nome cru, sem tradutor), que pede a mensagem e manda
	/// `Telepathy:#id:mensagem`. Direta (uma mente so) quando o nome ja veio sem a mensagem.
	/// </summary>
	private EscolhaDeTecnica EscolhaDaTelepatiaG4(ServerPlayer pl, IEnumerable<ServerPlayer> mentes, bool direta) =>
		new("Telepathy", "Telepatia", "Escolha a mente; depois escreva a mensagem.", direta,
			[.. mentes.Select(o => OpcaoDeTecnica.ComTexto(NomePra(pl, o), "", "Telepathy:#" + o.Id + ":",
														  string.Format("o que dizer na mente de {0}?", NomePra(pl, o)), "", rotuloCru: true))]);

	// =====================================================================
	// REVIVE -- kai.dm:65 (racial) **e** OtherworldRankSkills.dm:217 (cargo)
	// =====================================================================
	/// <summary>
	/// A SKILL DE CARGO QUE COBRA O PRECO. `/datum/skill/rank/Revive`
	/// (`OtherworldRankSkills.dm:123-140`), concedida por NOVE cargos.
	///
	/// Ela e a IRMA CARA da racial `/datum/skill/kai/Revive` (`kai.dm:48-63`): os dois `after_learn`
	/// dao um verb chamado `Revive`, e os dois verbs sao codigo DIFERENTE. Quem tem esta paga; quem
	/// so tem a racial, nao. Ver <see cref="RessuscitarG4"/>.
	/// </summary>
	private const string SkillDeCargoDoRevive = "/datum/skill/rank/Revive";

	/// <summary>
	/// TRAZ UM MORTO DE VOLTA e o puxa pra onde voce esta.
	///
	/// ============================ SAO DUAS TECNICAS COM O MESMO NOME, E AGORA AS DUAS ESTAO AQUI ============================
	/// O DM tem **dois** verbs `Revive`, dados por skills diferentes, com corpos diferentes:
	///
	///   * `mob/keyable/verb/Revive` (`kai.dm:65-90`) -- da skill RACIAL `/datum/skill/kai/Revive`.
	///     Ressuscita e acabou (no DM; desde 2026-10-29, o pedido 165, cobra a vida de quem usa, como a de cargo);
	///   * `mob/Rank/verb/Revive` (`OtherworldRankSkills.dm:217-267`) -- da skill de CARGO
	///     `/datum/skill/rank/Revive`, que os nove cargos do Outro Mundo concedem. Alem de
	///     ressuscitar, ela CONTA (`M.ResurrectedCount += 1`, `:237`) e, **a partir da segunda volta
	///     daquela alma**, mata quem ressuscitou (`:241-245`):
	///
	///         if(M.ResurrectedCount>1)
	///             to_chat(view(usr), "[usr] trades [usr]'s life for the resurrection!")
	///             usr.dead=1
	///
	/// Ate esta sessao so a racial estava portada, e o comentario que ficava aqui dizia por que: *"ele
	/// depende de um contador de ressurreicoes por personagem que o port ainda nao guarda"*. O contador
	/// agora existe (`Fighter.ResurrectedCount`) e a versao de cargo entrou -- **ao lado
	/// desta e nao no lugar dela**, como o comentario antigo pediu.
	///
	/// QUEM DECIDE QUAL DAS DUAS RODA E O LIVRO, e nao o cargo: ter a skill de cargo e o que importa.
	/// A diferenca aparece no caso que existe -- um ex-Kaio que foi ENSINADO (`teacher`, o `wastaught`
	/// que a `DadivaDeCargo.Revogavel` poupa) continua com a versao cara depois de largar o trono, que
	/// e o que o `treeshrink` do original tambem faria.
	///
	/// O ALCANCE NAO E O DO DM, E A DIVERGENCIA E ANTIGA: la a versao de cargo varre `get_step(usr,
	/// usr.dir)` -- **so o tile pra onde voce esta virado** -- e a racial varre `view(1)`. Aqui as duas
	/// usam o mesmo <see cref="AlvoDeTecnica"/> de um tile de raio, que e a adjacencia deste port (o
	/// movimento e continuo, nao ha "o tile da frente"). Separa-las agora inventaria uma regra de mira
	/// que nenhuma outra tecnica corpo-a-corpo deste port tem.
	///
	/// O `input()` de escolha entre varios mortos no mesmo tile (`:246-248`) tambem nao veio: o
	/// `AlvoDeTecnica` pega o mais proximo, que e a convencao de todo alvo adjacente deste port.
	/// ==========================================================================================================
	///
	/// O `ReviveMe()` do DM (Death.dm:143) ja cura tudo, enche Ki e folego e faz membro decepado
	/// CRESCER DE NOVO -- entao a versao de skill parecer "mais pobre" e ilusao de leitura: os
	/// dois caminhos devolvem o corpo inteiro, a de cargo so escreve de novo o que o proc ja fez.
	///
	/// O `aged_out` (Death.dm:144) JA ENTROU: quem morreu de VELHICE nao volta por meio nenhum, so
	/// pela reencarnacao do Enma. Este comentario dizia "quando tiver morte por idade, o teste e a
	/// primeira linha daqui" -- a morte por idade agora existe (ver `MorrerDeVelhice`), e o
	/// teste esta onde ele foi encomendado: no alvo, antes de qualquer cura.
	/// </summary>
	private void RessuscitarG4(ServerPlayer pl)
	{
		// `if(!usr.dead)` -- o morto nao ressuscita ninguem, nem a si mesmo
		if (pl.Ficha.dead) { Avisar(pl, "você precisa estar vivo pra trazer alguém de volta."); return; }

		ServerPlayer? alvo = AlvoDeTecnica(pl, RaioDeUmTileG4, o => o.Ficha.dead);
		if (alvo == null)
		{
			// as duas recusas do DM em uma: ou nao ha ninguem do lado, ou quem esta nao morreu
			ServerPlayer? vivo = AlvoDeTecnica(pl, RaioDeUmTileG4, _ => true);
			Avisar(pl, vivo != null ? $"{vivo.NomeVisto} não está morto." : "não ha nenhum morto ao seu lado.");
			return;
		}

		// `if(M.aged_out) return` (`Death.dm:144`) -- A VELHICE NAO TEM VOLTA. E a primeira coisa
		// depois de achar o alvo e ANTES de qualquer cura, senao o corpo seria remontado e so entao
		// recusado. So a reencarnacao do Enma desfaz isto.
		if (alvo.Ficha.aged_out)
		{
			Avisar(pl, $"{alvo.NomeVisto} morreu de velhice -- nenhum poder traz de volta quem o tempo levou.");
			return;
		}

		// --- o `ReviveMe()` do DM, membro a membro -------------------------
		alvo.Combate.Reviver(1, SegundosDeCarencia);   // corpo INTEIRO, decepado incluso
		alvo.Ficha.Ki = alvo.Ficha.MaxKi;
		alvo.Ficha.stamina = alvo.Ficha.maxstamina;
		alvo.RelogioDaMorte = 0;                       // o percurso da morte perde a corrida
		AjustarGanhoDoRabo(alvo);
		alvo.Ficha.Statify();

		// --- `M.loc = locate(usr.x, usr.y, usr.z)` -------------------------
		// (2026-10-19) QUEM VOLTA A VIDA DENTRO DO OUTRO MUNDO ACORDA NO MUNDO DOS VIVOS, no berco -- escolha do dono quando o King
		// Yemma passou a ir la reviver (`GameServer.TravessiaDoJuiz.cs`). Puxado pra perto de quem o reviveu ele ficaria VIVO no
		// Outro Mundo, sem porta de saida (as passagens de la so levam ao Ceu e ao Inferno). Vai pelo funil do renascer -- o berco,
		// ou o dominio escolhido --, o mesmo da volta paga do Enma.
		bool doAlem = Alem.EhOAlem(alvo.Zone) && !RevividoFicaNoAlemDeTeste;
		if (doAlem) MandarProBerco(alvo);
		else PuxarParaG4(alvo, pl.Zone, pl.Pos);

		// ============================ E AQUI A VERSAO DE CARGO COBRA ============================
		// `M.ResurrectedCount += 1` (`OtherworldRankSkills.dm:237`) -- e ele so e escrito pela versao
		// de CARGO. A racial nao conta, entao ressuscitar de graca com a skill de raca nao encarece a
		// proxima volta daquela alma. E o DM que separa assim, e a separacao e o balanceamento: o
		// contador so cresce quando um dos nove cargos usa o poder.
		bool deCargo = pl.Livro?.Sabe(SkillDeCargoDoRevive) == true;
		if (deCargo) alvo.Ficha.ResurrectedCount++;

		Persistir(alvo);

		Avisar(pl, doAlem
			? $"você traz {alvo.NomeVisto} de volta: a alma desce pro mundo dos vivos e acorda em casa."
			: $"você traz {alvo.NomeVisto} de volta, e o corpo se refaz aos seus pes.");
		Avisar(alvo, $"{pl.NomeVisto} trouxe você de volta ao mundo dos vivos!");
		GD.Print($"[server] {pl.Name} RESSUSCITOU {alvo.Name}"
				 + (deCargo ? $" (volta n.{alvo.Ficha.ResurrectedCount}, pelo cargo)" : " (skill racial)"));

		// ============================ TODA VOLTA CUSTA A VIDA DE QUEM RESSUSCITA ============================
		// No DM era `if(M.ResurrectedCount>1)` (`:241-245` e `:262-266`): so a versao de CARGO cobrava, e so a partir
		// da segunda volta de uma alma. (2026-10-29, o pedido 165) O dono, depois de saber disso: *"faça o revive tanto
		// de kaio quanto dos ranks matarem o usuario, e n ser possivel usar enquanto morto"* -- agora as DUAS cobram, e
		// desde a primeira volta (o morto ja e recusado na primeira linha deste metodo). O contador de cargo continua
		// contando, mas nao decide mais nada.
		//
		// A MORTE VAI PELA PORTA (`Combate.Morrer`), e nao escrevendo `Ficha.dead = true` como o DM
		// faz: e ela que arma o relogio da morte, marca a aureola pra viagem, deixa o cadaver e roda o
		// funil de derrota. Escrever o campo na mao deixaria um morto sem relogio -- o defeito que o
		// cabecalho do `GameServer.Sol.cs` ja documenta ("a morte tem UMA porta").
		//
		// `ignorarSeguro: true`: este preco nao e uma luta, e a Aura of Destruction do Deus da
		// Destruicao (o unico seguro do jogo) nao deve poder segurar um pagamento que o proprio
		// portador escolheu fazer. E a mesma escolha que a absorcao e o verb de admin ja fazem.
		// ======================================================================================
		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash))
			Avisar(o, $"{pl.NomeVisto} troca a própria vida pela ressurreição de {alvo.NomeVisto}!");
		pl.Combate?.Morrer(ignorarSeguro: true);
		GD.Print($"[server] {pl.Name} MORREU pagando a volta de {alvo.Name}"
				 + (deCargo ? $" (a {alvo.Ficha.ResurrectedCount}a, pelo cargo)" : " (skill racial)"));
	}

	// =====================================================================
	// RIFT TELEPORT -- demigod.dm:43
	// =====================================================================
	/// <summary>
	/// OS ONZE DESTINOS do `input(...) in list(...)` de demigod.dm:52, na ordem em que aparecem
	/// la, mapeados pro nome de zona deste port.
	///
	/// DOIS FICARAM DE FORA quando a lista foi escrita: "Large Space Station" (o port so tinha a
	/// pequena, z27) e o nome "Icer Planet" do menu, que aqui e a zona "Icer" (z04) -- mesmo lugar,
	/// nome curto. (2026-12-07, o pedido 312) A grande existe hoje (o Kai Kai a lista) e continua
	/// fora daqui: entrar nela e regra de jogo, e o pedido nao a mudou.
	///
	/// A LISTA E FIXA E ISSO E A TECNICA. Nao e um teleporte pra qualquer lugar: o poder alcanca
	/// ESTES mundos e mais nenhum, e e isso que impede o rasgo de aposentar a viagem espacial.
	/// </summary>
	private static readonly string[] DestinosDoRasgoG4 =
	[
		"Earth", "Namek", "Vegeta", "Icer", "Arconia", "Desert", "Arlia",
		"Small_Space_Station", "Afterlife", "Heaven",
	];

	// =====================================================================
	// O SALTO DE PLANETA -- o que o RiftTeleport, o Atalho Sagrado, o Kai Kai, o Devil Bringer e a
	// Transmissao dividem
	// =====================================================================
	/// <summary>
	/// QUANDO CADA UM PODE SALTAR DE NOVO -- o `inteleport` do DM, que virou um segundo de recarga.
	/// Era um dicionario por verb (`_prontoRiftG4`, `_prontoSaltoG11`); e o mesmo espaco se
	/// recompondo, entao e um so.
	/// </summary>
	private readonly Dictionary<int, long> _saltoPronto = [];

	private const long RecargaDoSaltoMs = 1000;

	/// <summary>
	/// A PORTA DE TODO SALTO DE PLANETA -- a UNIAO das recusas dos quatro verbs, valendo pros quatro:
	/// caido, atordoado, meditando/treinando, em transe, PRESO NUM AGARRAO, SELADO e COM UM RAIO NA
	/// MAO. As tres ultimas eram so do Kai Kai/Devil Bringer (`kai.dm:114`: `grabParalysis`,
	/// `Planet != "Sealed"` e o raio que planta o corpo); o RiftTeleport e o Atalho Sagrado nao as
	/// perguntavam -- decisao do dono (superconjunto): rasgar a realidade com alguem te segurando ou
	/// com um raio canalizado na mao e o mesmo absurdo em qualquer um dos quatro.
	///
	/// A RECUSA VEM COM MOTIVO: o DM sai calado nas mudas (`if(!usr.canmove || usr.KO ...) return`),
	/// e uma recusa que nao diz qual porta fechou obriga o jogador a adivinhar.
	/// </summary>
	private bool PodeSaltarDePlaneta(ServerPlayer pl, out string porque)
	{
		// (2026-10-15) O FANTASMA DE PE NAO ESTA CAIDO, mas continua sem saltar: o morto sai do Outro Mundo PAGANDO (as
		// esferas, a tecnica de reviver de um vivo, o Enma) e nao por conta propria -- a regra da morte do dono. So a frase muda.
		porque = pl.Ficha.KO || EhCadaver(pl) ? "nao da, caido."
			: pl.Ficha.dead ? "um morto nao sai do Outro Mundo por conta propria."
			: pl.Combate is { Stun: > 0 } ? "voce ainda esta atordoado."
			: pl.Ficha.med || pl.Ficha.train ? "voce precisa parar de treinar pra se concentrar nisto."
			: NaMente(pl) ? "primeiro saia do transe."
			// DE DENTRO DE UM MAJIN NAO SE SALTA: a saida e vencer a imagem dele. (No DM a pergunta nao
			// e feita -- divergencia declarada no cabecalho do `GameServer.AbsorcaoMajin.cs`.)
			: DentroDeUmMajin(pl) ? "daqui de dentro nao: a saida e vencer a imagem de quem absorveu voce."
			: Agarrado(pl) ? "preso num agarrao voce nao se concentra."
			: pl.Selo.Preso ? "daqui de dentro nao."
			: _canais.ContainsKey(pl.Id) ? "com um raio na mao nao da pra se concentrar nisto."
			// E O RESTO DE ONDE NAO SE SAI -- a prisao da Sala do Tempo, o bolso da fusao, a espera do torneio: a
			// pergunta de TODO teleporte (`PorQueNaoSaiDaqui`, `GameServer.Validacoes.cs`). As tres de cima ja
			// estavam nesta lista; as outras nao estavam em nenhuma.
			: PorQueNaoSaiDaqui(pl);
		return porque.Length == 0;
	}

	/// <summary>
	/// ESCOLHE O DESTINO numa lista, como o `input() in list(...)` do DM. Sem argumento abre a TELA DE
	/// DESTINOS do verbo (<paramref name="tela"/>; 2026-12-07, o pedido 312 -- antes listava no chat e
	/// mandava digitar) e nao adivinha: o DM SEMPRE abre o menu, e todo verb de teleporte deste port
	/// mostra a lista no primeiro aperto -- um que agisse no primeiro clique seria o unico jeito de alguem
	/// ir parar noutro planeta sem querer. Fora da lista, sem mapa carregado ou ja estando la, diz por
	/// que. Nulo = ja falou.
	/// </summary>
	private string? EscolherDaLista(ServerPlayer pl, string destino, string[] lista, string oQue, TelaDeDestinos tela)
	{
		if (destino.Length == 0)
		{
			MandarATelaDeDestinos(pl, tela, lista);
			return null;
		}
		string? escolhido = null;
		foreach (string d in lista)
			if (string.Equals(d, destino, StringComparison.OrdinalIgnoreCase)) { escolhido = d; break; }
		if (escolhido == null)
		{
			Avisar(pl, $"{oQue} nao alcanca '{destino}'. Alcanca: {string.Join(", ", lista)}");
			return null;
		}
		if (_catalogo?.Get(escolhido) == null) { Avisar(pl, $"{escolhido} nao tem mapa carregado neste servidor."); return null; }
		if (string.Equals(escolhido, pl.Zone.Name, StringComparison.Ordinal)) { Avisar(pl, $"voce ja esta em {escolhido}."); return null; }
		return escolhido;
	}

	/// <summary>
	/// QUEM VAI JUNTO: todo corpo VIVO e simulado a um tile e meio -- o `for(var/mob/M in oview(1))`
	/// do DM, que leva NPC tambem. E a regra do Kai Kai; o Atalho Sagrado levava so pessoas
	/// (`EhPessoa`) e passa a levar o que o DM leva (decisao do dono). Colhida ANTES do primeiro
	/// `MoveToZone`: ele mexe na lista da zona, e varrer uma lista que esta sendo mexida e o
	/// "Collection was modified" que o `_npcsPraTirar` deste projeto ja existe pra evitar.
	///
	/// QUEM NAO PODE SER TIRADO DE ONDE ESTA NAO VAI DE CARONA (<see cref="PorQueNaoSaiDaqui"/>): sem esta
	/// pergunta o preso da Sala do Tempo saia dela encostado em quem saltasse, e quem espera a vez no torneio era
	/// levado embora da area de espera. Ele fica, e quem salta vai sem ele.
	/// </summary>
	private List<ServerPlayer> LevarCaronas(ServerPlayer pl)
	{
		var caronas = new List<ServerPlayer>();
		// (2026-11-01, o pedido 212) quem joga da mesma conexao nao vai de carona -- ver `GameServer.MesmoIp.cs`
		foreach (ServerPlayer o in ZoneList(pl.Zone.Hash))
			if (o != pl && !o.Ficha.dead && !UsoNoMesmoIp(pl, o) && _players.ContainsKey(o.Id) && Vec2.Distance(o.Pos, pl.Pos) <= RaioDeUmTileG4
				&& PorQueNaoSaiDaqui(o).Length == 0)
				caronas.Add(o);
		return caronas;
	}

	/// <summary>
	/// O SALTO EM SI: quem salta e as caronas vao pro mesmo ponto -- por `MoveToZone` se e outra
	/// zona, por <see cref="CravarPosicao"/> se e a mesma (a Transmissao pode chegar ao lado de quem
	/// esta neste planeta). Cada carona ouve <paramref name="fraseDaCarona"/> ("te leva junto...").
	/// </summary>
	private void Saltar(ServerPlayer pl, ZoneKey zona, Vec2 ponto, List<ServerPlayer> caronas, string fraseDaCarona)
	{
		if (pl.Zone.Hash == zona.Hash) CravarPosicao(pl, ponto); else MoveToZone(pl.Id, zona, ponto);
		foreach (ServerPlayer c in caronas)
		{
			if (c.Zone.Hash == zona.Hash) CravarPosicao(c, ponto); else MoveToZone(c.Id, zona, ponto);
			Avisar(c, $"{pl.NomeVisto} {fraseDaCarona}");
		}
	}

	/// <summary>
	/// DEFEITO INJETADO (`--kaikaiteste` familia 9): o salto de planeta volta a pousar no ponto fixo de antes, o `SpawnPos` (249,250)
	/// -- a agua de Namek, a rocha de Icer. Lido pelo <see cref="ChegadaDoSaltoDePlaneta"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool ChegadaNoPontoFixoDeTeste;

	/// <summary>
	/// ONDE O SALTO DE PLANETA POUSA: no BERCO do planeta (<see cref="PontoDeNascimento"/> -- o marco do mapa do BYOND, conferido contra
	/// a colisao pelo `PontoLivrePerto`, que recusa parede, beirada e agua).
	///
	/// (2026-10-24, dono: "Usar o berco do planeta") Ate aqui o Kai Kai, o Devil Bringer e o Rasgo Dimensional pousavam no `SpawnPos`
	/// fixo, o (249,250) que foi escrito pro campo aberto da Terra. Nos doze destinos do Kai Kai ele so e chao em cinco: e AGUA em Namek
	/// (a foto 4 da r1 do `kaikai`: o Kaioshin chegando no meio do lago), em Arconia e no Ceu, ROCHA em Icer, NUVEM no Afterlife, e
	/// FORA DO MAPA nas duas estacoes (que tem 200x200). O DM sorteia um chao andavel do planeta (`SpawnPoints.dm:113-124`); o berco e
	/// o ponto fixo e reproduzivel que o port ja tem pra isso. O Atalho Sagrado continua nas coordenadas dele, e o mundo gerado, no
	/// ponto que o gerador garantiu (o Kai Kai nao passa por aqui pra ele).
	/// </summary>
	private Vec2 ChegadaDoSaltoDePlaneta(ZoneKey zona) => ChegadaNoPontoFixoDeTeste ? SpawnPos : PontoDeNascimento(zona);

	/// <summary>
	/// UM SALTO DE PLANETA INTEIRO, na ordem do DM: porta, recarga, preco, destino, carona, emote,
	/// cobranca, salto. O que muda entre os dois verbs que passam por aqui -- o Rasgo e o Atalho; o Kai Kai e, desde 2026-12-07 (o
	/// pedido 312), o Devil Bringer saltam pelo `SaltarPelaTela` -- sao parametros: a lista, o preco (Ki CHEIO
	/// que zera, ou METADE que paga metade: o Atalho Sagrado, `usr.Ki >= MaxKi/2` e `Ki /= 2`), se
	/// leva carona, o ponto de chegada (o berco do planeta, <see cref="ChegadaDoSaltoDePlaneta"/>, salvo
	/// o Atalho, que cai em coordenadas proprias do DM) e as frases. Devolve o destino escolhido e quantas
	/// caronas foram, pra fala de chegada de cada verb. Os `sleep(1)`/`spawn(1)` que escalonavam a chegada
	/// no DM nao vieram: despacho sincrono.
	/// </summary>
	private bool SaltarDePlaneta(ServerPlayer pl, string destino, string[] lista, string oQue, TelaDeDestinos tela,
								 bool kiCheio, bool comCarona, string emote, string fraseDaCarona,
								 Func<ZoneKey, Vec2>? pontoDeChegada, out string escolhido, out int levou)
	{
		escolhido = ""; levou = 0;
		if (!PortaDoSaltoDePlaneta(pl, kiCheio)) return false;

		string? alvo = EscolherDaLista(pl, destino, lista, oQue, tela);
		if (alvo == null) return false;
		escolhido = alvo;

		List<ServerPlayer> caronas = PagarOSaltoDePlaneta(pl, kiCheio, comCarona, emote);
		ZoneKey z = ZoneKey.Premade(alvo);
		Saltar(pl, z, pontoDeChegada?.Invoke(z) ?? ChegadaDoSaltoDePlaneta(z), caronas, fraseDaCarona);
		levou = caronas.Count;
		return true;
	}

	/// <summary>
	/// A PORTA, A RECARGA E O PRECO de todo salto de planeta, nesta ordem e sem cobrar nada: quem pode, se o espaco ja se recompos e
	/// se ha a energia que o salto pede. Separada do <see cref="SaltarDePlaneta"/> (2026-10-23) porque o Kai Kai com tela pergunta o
	/// mesmo ANTES de abrir a lista (o `input()` do DM so abre com Ki cheio, `kai.dm:115`) e de novo no clique -- uma copia destas
	/// linhas la seria a segunda nocao de "Ki cheio" do jogo. Fala o motivo quando recusa.
	///
	/// (2026-10-27, o pedido 135) COM UM PRECO FIXO (o Kai Kai), o pedagio e esse preco -- e nao o tanque cheio.
	/// (2026-12-07, o pedido 312) O Devil Bringer paga o mesmo preco, e a recusa diz de quem e: <paramref name="fixo"/> leva o preco E
	/// quem cobra ("o Kai Kai", "o Devil Bringer"), juntos -- um preco sem dono daria uma recusa sem sujeito.
	/// </summary>
	private bool PortaDoSaltoDePlaneta(ServerPlayer pl, bool kiCheio, (double Preco, string Quem)? fixo = null)
	{
		if (!PodeSaltarDePlaneta(pl, out string porque)) { Avisar(pl, porque); return false; }
		if (EmEspera(pl, _saltoPronto, "o espaco em volta de voce ainda esta se recompondo")) return false;

		if (fixo is { } cobra)
		{
			if (pl.Ficha.Ki >= cobra.Preco) return true;
			Avisar(pl, string.Format("{0} pede {1:0} de Ki, e você tem {2:0}.", cobra.Quem, cobra.Preco, pl.Ficha.Ki));
			return false;
		}

		// `usr.Ki >= usr.MaxKi` -- KI CHEIO, com meio ponto de folga: o Ki do port e float recalculado
		// por tique, e exigir igualdade exata recusaria quem esta com 99,9999% por arredondamento.
		double pedagio = kiCheio ? pl.Ficha.MaxKi - 0.5 : pl.Ficha.MaxKi / 2;
		if (pl.Ficha.Ki < pedagio)
		{
			Avisar(pl, kiCheio
				? $"isso pede Ki cheio: {pl.Ficha.Ki:0} de {pl.Ficha.MaxKi:0}."
				: $"isso pede metade da energia ({pedagio:0}) e voce tem {pl.Ficha.Ki:0}.");
			return false;
		}
		return true;
	}

	/// <summary>
	/// O PAGAMENTO de um salto ja decidido: quem vai de carona (colhido ANTES do primeiro `MoveToZone`, ver
	/// <see cref="LevarCaronas"/>), o emote, o Ki e a recarga. Devolve as caronas. (2026-10-27, o pedido 135) Com
	/// <paramref name="custoFixo"/> (o Kai Kai e, desde 2026-12-07, o Devil Bringer), desconta esse preco -- e nao zera.
	/// </summary>
	private List<ServerPlayer> PagarOSaltoDePlaneta(ServerPlayer pl, bool kiCheio, bool comCarona, string emote, double? custoFixo = null)
	{
		List<ServerPlayer> caronas = comCarona ? LevarCaronas(pl) : [];
		Falar(pl, Protocol.Fala.Emote, emote);
		pl.Ficha.Ki = custoFixo is { } preco ? Math.Max(0, pl.Ficha.Ki - preco)
			: kiCheio ? 0 : pl.Ficha.Ki / 2;   // `usr.Ki = 0` -- ZERA, nao desconta; o Atalho paga metade
		_saltoPronto[pl.Id] = NowMs() + RecargaDoSaltoMs;
		return caronas;
	}

	/// <summary>
	/// RIFT TELEPORT -- `demigod.dm:43`. Ki cheio que zera, sem carona (o verb nao tem `oview(1)`).
	///
	/// FICOU DE FORA: o `input("X Location?")` do DM, que deixa escolher a coordenada exata de
	/// chegada. Isso e teleporte cirurgico pra dentro de qualquer lugar do mapa de destino --
	/// inclusive pra dentro de parede, que o DM nem confere. Aqui a chegada e o berco do planeta
	/// (<see cref="ChegadaDoSaltoDePlaneta"/>, 2026-10-24), que e chao conferido.
	/// </summary>
	private void RasgoDimensionalG4(ServerPlayer pl, string destino)
	{
		if (!SaltarDePlaneta(pl, destino, DestinosDoRasgoG4, "seu rasgo", KaiKai.TelaRasgo,
							 kiCheio: true, comCarona: false, emote: "rasga o ar e desaparece dentro dele.",
							 fraseDaCarona: "", pontoDeChegada: null, out string escolhido, out _))
			return;
		MandarEfeito(pl, "rasgo", RecargaDoSaltoMs);
		Avisar(pl, $"você atravessa o rasgo e chega em {escolhido}, sem uma gota de energia.");
		GD.Print($"[server] {pl.Name} rasgou ate {escolhido}");
	}

	// =====================================================================
	// CHRONO TRIGGER -- kanassa-jin.dm:108
	// =====================================================================
	/// <summary>
	/// CRAVA UM PONTO NO TEMPO; usar de novo volta pra ele e apaga o ponto.
	///
	/// O CUSTO FICOU DE FORA, e isso e uma falta e nao uma escolha de balanceamento: o DM cobra
	/// `stored_time -= 100` (cem de tempo guardado, "dez anos"), e `stored_time` e uma moeda de
	/// um sistema inteiro -- os Kanassa-jin a acumulam vivendo e a gastam em varias tecnicas de
	/// tempo. O port nao tem essa moeda. INVENTAR um custo aqui (tanto de Ki, tanta recarga)
	/// seria escolher sozinho o balanceamento de um sistema que ainda vai ser portado, e o custo
	/// errado num poder que DESFAZ A MORTE e pior que custo nenhum: uma vez publicado, mexer nele
	/// e nerf. Entao fica de graca e anotado, pra entrar junto com o `stored_time`.
	///
	/// O QUE O PONTO GUARDA e o estado inteiro, nao uma diferenca -- ver <see cref="PontoCronoG4"/>.
	/// </summary>
	private void GatilhoCronicoG4(ServerPlayer pl)
	{
		// --- JA HA PONTO: volta pra ele e o apaga ---------------------------
		if (_pontoCronoG4.TryGetValue(pl.Id, out PontoCronoG4? cp))
		{
			// VOLTAR NO TEMPO E UM TELEPORTE, e ele nao tinha portao nenhum (o verb do DM tambem nao tem,
			// `kanassa-jin.dm:108-121` -- mas la nao ha prisao de onde fugir): o preso da Sala do Tempo cravava o
			// ponto na Terra antes de entrar e saia por ele; o absorvido saia de dentro do Majin. A recusa vem ANTES
			// de gastar o ponto, que continua cravado pra quando ele puder sair.
			if (PorQueNaoSaiDaqui(pl) is { Length: > 0 } preso) { Avisar(pl, preso); return; }
			_pontoCronoG4.Remove(pl.Id);

			Falar(pl, Protocol.Fala.Emote, "volta no tempo!");

			pl.Ficha.Ki = cp.Ki;
			pl.Ficha.stamina = cp.Stamina;
			// (2026-12-02, o pedido 281) A IDADE DO PONTO, nos DOIS campos (a da ficha faltava: o poder contava a idade de antes ate o
			// proximo login). O gancho de quem escreve a idade vem depois da vida e da morte do ponto, logo abaixo.
			int idadeDeAntes = pl.Idade;
			pl.Idade = cp.Idade;
			pl.Ficha.Idade = IdadeDoCorpo(pl);

			// `dead = cp.dead` -- E ISTO QUE DESFAZ A MORTE. Nos dois sentidos: um ponto cravado
			// vivo ressuscita, e um ponto cravado MORTO mata de volta quem foi revivido depois.
			if (pl.Ficha.dead && !cp.Morto)
			{
				pl.Combate.Reviver(1, SegundosDeCarencia);
				pl.RelogioDaMorte = 0;
				AjustarGanhoDoRabo(pl);
			}
			else if (!pl.Ficha.dead && cp.Morto) pl.Combate.Morrer();   // o prazo sai do gancho `AoMorrer`
			AIdadeMudou(pl, idadeDeAntes);   // ver `GameServer.Calendario.cs`

			// A VIDA VEM DEPOIS DO REVIVER, e a ordem e o conserto de um defeito de verdade: a
			// primeira versao escrevia a vida de cada membro ANTES deste bloco, e o `Reviver()`
			// logo abaixo restaura o corpo INTEIRO -- entao voltar pra um ponto cravado VIVO
			// estando MORTO devolvia o corpo cheio, e nao a vida que estava no ponto. A tecnica
			// promete devolver AQUELE instante; devolver mais do que ele e um presente silencioso.
			double dif = cp.Hp - pl.Ficha.HP;
			if (dif > 0) pl.Combate.Corpo.Curar(dif);
			else if (dif < 0)
			{
				// DESVIO DELIBERADO: o DM usa `SpreadDamage`, que passa pelo funil de dano e pode
				// QUEBRAR membro, nocautear e ate decepar. Reverter pra um estado PIOR e virar
				// aleijado no processo transformaria a tecnica em roleta -- o ponto promete
				// devolver o corpo daquele instante, e um membro a menos nao estava no instante.
				// Aqui a vida sai uniforme de cada membro que ainda existe, com piso de 1.
				foreach (Jandirus.Core.Combat.BodyPart p in pl.Combate.Corpo.Partes)
				{
					if (p.Decepado) continue;
					p.Vida = Math.Max(1, p.Vida + dif);
				}
			}
			pl.Combate.SincronizarVida();

			PuxarParaG4(pl, cp.Zona, cp.Pos);
			pl.Ficha.Statify();
			Persistir(pl);

			MandarEfeito(pl, "crono", 0);
			Avisar(pl, $"o tempo se dobra e devolve você ao instante que cravou "
					 + $"({(NowMs() - cp.CravadoEm) / 1000.0:0}s atras).");
			GD.Print($"[server] {pl.Name} voltou ao ponto cronico");
			return;
		}

		// --- NAO HA PONTO: crava -------------------------------------------
		// ONDE NAO SE CHEGA POR TELEPORTE NAO SE CRAVA PONTO: um ponto dentro da Sala do Tempo seria a chave
		// permanente dela (sem Guardiao, sem lotacao, sem recarga), e um dentro de uma mente ou de um Majin
		// devolveria o corpo a um bolso que ja nao e dele.
		if (ZonaFechadaAoTeleporte(pl.Zone))
		{
			Avisar(pl, "aqui dentro o tempo não aceita âncora: o ponto não se crava.");
			return;
		}
		Falar(pl, Protocol.Fala.Emote, "se concentra, e solta um pouco de tempo.");

		_pontoCronoG4[pl.Id] = new PontoCronoG4
		{
			Hp = pl.Ficha.HP,
			Ki = pl.Ficha.Ki,
			Stamina = pl.Ficha.stamina,
			Morto = pl.Ficha.dead,
			Idade = pl.Idade,
			Zona = pl.Zone,
			Pos = pl.Pos,
			CravadoEm = NowMs(),
		};

		MandarEfeito(pl, "crono", -1);
		Avisar(pl, $"você crava um ponto no tempo aqui: {pl.Ficha.HP:0} de vida, {pl.Ficha.Ki:0} de energia. "
				 + "Usar de novo devolve você a este instante.");
		GD.Print($"[server] {pl.Name} cravou ponto cronico em {pl.Zone}");
	}

	// =====================================================================
	// LIFE SUCK -- demon.dm:75
	// =====================================================================
	/// <summary>`sleep(3000)` -- os 300 segundos que o DM segura o `absorbing` ligado.</summary>
	private const long RecargaDaSuccaoMsG4 = 300_000;

	/// <summary>
	/// SE ALIMENTA DE UM NOCAUTEADO VIVO ao lado. E a unica absorcao do jogo que NAO mata.
	///
	/// AS DUAS FORMULAS DE BP, literais de demon.dm:100-103:
	///   mais fraco que o alvo:  BP += capcheck( ((M.BP / M.BPMod) * usr.BPMod) / 4 )
	///   mais forte que o alvo:  BP += capcheck(  (M.BP / M.BPMod)              / 8 )
	///
	/// A DIVISAO PELO `BPMod` DO ALVO e o coracao das duas: `BPMod` e o multiplicador racial, e
	/// dividir por ele converte o poder do outro pra uma moeda neutra -- sem isso, absorver um
	/// membro de raca multiplicadora daria poder que aquela raca so tem por SER daquela raca. O
	/// ramo de baixo remultiplica pelo SEU `BPMod` (voce recebe na sua propria moeda); o ramo de
	/// cima nao remultiplica, e essa assimetria e do DM -- quem ja e mais forte leva menos e leva
	/// cru, que e coerente com o /8 contra o /4.
	///
	/// UM DEFEITO DO DM CONSERTADO: la os dois `if` sao INDEPENDENTES, e o primeiro ja somou no
	/// `usr.BP` antes de o segundo ser testado. Com o alvo pouco acima de voce (voce 100, ele
	/// 110), o primeiro ramo paga, seu BP passa de 110, e ai o segundo ramo tambem passa a valer
	/// e paga DE NOVO na mesma absorcao. Aqui e um `else`: os dois ramos sao o mesmo caso visto
	/// de dois lados, e sempre foi um so que deveria pagar.
	///
	/// FICOU DE FORA: (1) o `Lifespan` -- o DM transfere tempo de vida do alvo pro absorvedor
	/// (`declinetaken = (M.DeclineAge - M.Age)/10`, ele ganha /100 e o alvo perde /200), e o port
	/// nao tem tempo de vida nem idade de declinio; e essa e a metade TEMATICA da tecnica, o "you
	/// take their decline" da descricao. (2) `HasSoul` e `absorbable`, as duas chaves que marcam
	/// quem ja foi absorvido e quem tem alma pra absorver. (3) `Planet != "Sealed"`, que o port
	/// nao tem. Sem (2) o unico freio e a recarga de cinco minutos -- que e o freio principal
	/// tambem no DM.
	/// </summary>
	private void SugarVidaG4(ServerPlayer pl)
	{
		if (pl.Ficha.KO || EhCadaver(pl)) { Avisar(pl, "não da, caido."); return; }
		// O REFLEXO DA MENTE E A COPIA DO SPLIT FORM NAO TEM VIDA PROPRIA PRA DAR (`M.HasSoul`, `demon.dm:77-83`;
		// `mob/npc` nasce com `HasSoul = 0`): ver `CorpoDerivado`, no filtro abaixo, e a recusa dentro da mente.
		if (RecusarAbsorcaoNaMente(pl)) return;

		if (EmEspera(pl, _prontoSuccaoG4, "você ainda está digerindo a ultima alma")) return;
		long agora = NowMs();

		ServerPlayer? alvo = AlvoDeTecnica(pl, RaioDeUmTileG4, o => o.Ficha.KO && !o.Ficha.dead && !CorpoDerivado(o));
		if (alvo == null)
		{
			Avisar(pl, "o alvo precisa estar NOCAUTEADO, vivo, e ao seu lado.");
			return;
		}

		if (RecusarPredacao(pl, alvo)) return;   // (2026-12-16, o pedido 404) A vida.
		_prontoSuccaoG4[pl.Id] = agora + RecargaDaSuccaoMsG4;

		// --- tecnologia: `if(usr.techmod < M.techmod)` / `if(usr.techskill < M.techskill)` ---
		// Comer um cerebro melhor que o seu ensina. O +1 no `techmod` e literal do DM e e MUITO
		// (o padrao e 1, entao dobra o ritmo de estudo) -- fica como esta, com o gate que o DM
		// poe: so vale enquanto o outro for mais esperto que voce.
		if (pl.Ficha.techmod < alvo.Ficha.techmod) pl.Ficha.techmod += 1;
		if (pl.Ficha.techskill < alvo.Ficha.techskill) pl.Ficha.techskill += alvo.Ficha.techskill / 10;
		// (2026-12-15, o pedido 401) O ganho direto tambem respeita o teto, inclusive com nivel fracionario.
		pl.Ficha.NormalizarTecnologia();

		// --- `usr.Ki += M.MaxKi` -------------------------------------------
		// O TETO E DAQUI, NAO DO DM. La o Ki passa do maximo sem reclamar; aqui o `kiratio` do
		// `powerlevel()` e `Ki/MaxKi` SEM teto por cima (Fighter.Power.cs:40), entao Ki acima do
		// maximo viraria BP expresso de graca -- absorver duas vezes daria mais poder pela conta
		// de energia do que pela conta de absorcao.
		//
		// MAS O TETO E DO GANHO, NAO DO ESTOQUE. Escrito `Math.Min(..., MaxKi)` seco, ele fazia o
		// que a absorcao nunca prometeu: DERRUBAVA pra 100% quem chegasse comprimido a 140% pela
		// tecla C -- absorver um inimigo TIRAVA energia de quem estava sobrecarregado. Irmao do
		// `Nutricao.cs:134` e do `if (primeira)` do `GameServer.Formas.cs`; o remedio e o mesmo, e
		// nao afrouxa o teto: quem estava em 100% continua parando em 100%, e quem ja estava acima
		// so desce pelo caminho da carga (`CargaDeKi.PrecoDoExcesso`).
		pl.Ficha.Ki = Math.Min(pl.Ficha.Ki + alvo.Ficha.MaxKi,
							   Math.Max(pl.Ficha.MaxKi, pl.Ficha.Ki));

		// --- as duas formulas de BP ----------------------------------------
		double bpAlvo = alvo.Ficha.BP;
		// o `/4` e o `/8` do DM sao a conta do `absorb(M, 2, 8)`: `(downscaler/upscaler)` = 4, `downscaler` = 8
		double ganho = GanhoDeAbsorcao(pl.Ficha, alvo.Ficha, eficacia: 1, upscaler: 2, downscaler: 8);
		// (2026-12-06, o pedido 300) ATE A DERROTA DO VEGETA A SUCCAO TAMBEM RENDE A PORCENTAGEM DO CORTE DA SAGA (o pedido 297 a cortava ate o
		// nivel do SSJ1 de cada um): ela soma direto no BP, por fora da base de ganho (`Fighter.BpGainBase`), e sem esta linha um nocauteado a
		// cada cinco minutos renderia a quem esta comecando mais que horas de treino
		ganho *= Jandirus.Core.Stats.CorteDaSaga.Fator;
		pl.Ficha.BP += ganho;

		// --- `absorbadd` -> o `AbsorbBP` do port ---------------------------
		// `absorbmod` (a fracao do BP absorvido que conta) e 1 no proto do DM -- Absorption.dm:5,
		// "1=100%" -- e o port nao tem o campo por personagem, entao entra como 1 literal.
		// `PowerPcnt/100` vira o `powerMod` do port (Controle de Poder), que ja e razao.
		double add = (bpAlvo / 2 + alvo.Ficha.AbsorbBP) * alvo.Ficha.powerMod * (alvo.Ficha.Anger / 100);
		if (pl.Ficha.AbsorbBP < add) pl.Ficha.AbsorbBP += pl.Ficha.CapCheck(add);

		pl.Ficha.Statify();
		Persistir(pl);

		Avisar(pl, $"você sente o mal dentro da alma de {alvo.NomeVisto} e a puxa pra dentro de si "
				 + $"(+{ganho:N0} de poder, +{alvo.Ficha.MaxKi:0} de energia).");
		Avisar(alvo, "você se sente drenado, como se a vida tivesse sido sugada do seu corpo.");
		Falar(pl, Protocol.Fala.Emote, $"parece sugar a vida direto de {alvo.NomeVisto}!");
		GD.Print($"[server] {pl.Name} sugou {alvo.Name}: +{ganho:0} BP");
	}

	// =====================================================================
	// DIRECT SSJ -- supersaiyan.dm:236
	// =====================================================================
	/// <summary>
	/// O SELETOR DE FORMA. Nao e tecnica: e o atalho que troca a escada por um numero.
	///
	/// O QUE ELE PULA E A ORDEM, NAO O REQUISITO. Este e o ponto inteiro e e facil de errar: o
	/// <see cref="EstadoDeForma.Avaliar"/> normal recusa com `ForaDeOrdem` quem tenta SSJ3 sem
	/// estar em SSJ2 -- e usar `Avaliar` inteiro aqui deixaria o seletor com zero funcao, porque
	/// so aceitaria exatamente o degrau seguinte, que e o que a tecla de transformar ja faz. Por
	/// isso os testes sao refeitos aqui SEM o de ordem: porta de BP base, maestria do degrau
	/// anterior, Ki e estado do corpo continuam valendo, um por um.
	///
	/// UMA TRAVA A MAIS QUE O DM NAO TEM: so pula pra forma cuja ESTREIA JA ROLOU. O DM deixa
	/// despertar uma forma nova direto pelo seletor, e isso atropela o unico momento em que a
	/// forma e um ACONTECIMENTO -- a primeira transformacao e cinematica, roda uma vez na vida do
	/// personagem, e chegar nela por uma caixa de numero e trocar a cena pela planilha. Despertar
	/// continua sendo subir a escada; o seletor e pra depois.
	///
	/// ============================ QUEM RECUSA LE A ESTREIA; QUEM TRADUZ LE A LIBERACAO ============================
	/// Este seletor lia `Despertou` nos tres pontos, e isso era UMA resposta ate os dois bits do
	/// <see cref="EstadoDeForma"/> serem separados. O SSJ4 e exatamente onde eles divergem: sair do
	/// Oozaru Dourado dominado LIBERA o SSJ4 sem gastar a estreia dele, de proposito (o dono: "a
	/// cinematica q fizemos toca na primeira vez q ele se transformar em ssj4 apertando o C").
	///
	/// O QUE ISSO CUSTAVA: esse jogador digitava `DirectSSJ:4`, o `Entrar()` aqui embaixo marcava a
	/// estreia e a chamada anunciava `estreia: false`. A cena mais cara da linha Saiyajin morria CALADA,
	/// por um caminho lateral -- o modo de falha que a separacao dos bits veio impedir, escondido no
	/// unico lugar que nao foi convertido junto.
	///
	/// A DIVISAO FICOU ASSIM, e os dois bits sao lidos de proposito:
	///   * <see cref="FormaDoNumeroG4"/> le `Despertou` -- ele so TRADUZ o numero digitado na forma que
	///     o jogador quis dizer. Sumir com a forma daria a mensagem errada ("nao e uma forma sua").
	///   * a guarda aqui le `JaViuAEstreia` -- e a UNICA que recusa, e ela diz qual das duas faltas e.
	///   * a lista MOSTRA a liberada sem estreia, marcada: ela e dele, so nao esta no atalho ainda.
	/// ==========================================================================================================
	///
	/// FICOU DE FORA: o ramo `Class == "Legendary"` (supersaiyan.dm:240), onde os numeros querem
	/// dizer outra coisa (1 = Restrained, 2 = SSJ, 3 = LSSJ) e a escada e a `lssj`. O port ainda
	/// nao tem a escada Legendary; quando tiver, e um segundo mapa de numeros aqui dentro.
	/// (2026-12-06, o pedido 301) O `Apeshit` (Oozaru), que no DM bloqueia o seletor inteiro, passou a barrar a ENTRADA em forma
	/// (`FeraRecusaAForma`, abaixo); o 0, que desce, continua livre.
	/// </summary>
	private void FormaDiretaG4(ServerPlayer pl, string arg)
	{
		if (!TemEscada(pl)) { Avisar(pl, "sua raca não tem essa escada de transformacao."); return; }

		EstadoDeForma est = pl.Forma;
		bool diluido = SangueDiluido(pl);

		if (arg.Length == 0) { ListarFormasDiretasG4(pl, est, diluido); return; }

		if (!double.TryParse(arg, System.Globalization.NumberStyles.Float,
							 System.Globalization.CultureInfo.InvariantCulture, out double n))
		{
			Avisar(pl, "diga o numero da forma: 0 (base), 1, 1.5, 2, 3 ou 4.");
			return;
		}

		// `round(input, 0.5)` -- o DM arredonda pro meio mais proximo antes de decidir
		n = Math.Round(n * 2, MidpointRounding.AwayFromZero) / 2;

		// --- 0 volta pra base ---------------------------------------------
		// O DM nao tem o 0 no ramo comum (a lista dele e 1-4) -- so o ramo Legendary chama
		// `Revert()`. Aceitar 0 aqui e coerencia: um seletor que leva a qualquer degrau e nao
		// consegue descer obrigaria o jogador a usar DOIS controles diferentes pra mesma coisa.
		if (n <= 0)
		{
			// E O DESTINO E O **PISO**, e nao o `IdBase` cravado: quem descansa numa forma
			// (`Catalogo.PisoDaEscada` -- hoje o Frost Demon, que tem sprite proprio no repouso e,
			// se for Mutante, 0,25x de multiplicador) tem que voltar PRA ELA. Cravar a base aqui
			// daria ao admin um caminho que o jogo nao tem: um Mutante em 1x sobre o BP
			// quadruplicado, so por ter digitado `DirectSSJ:0`.
			string piso = Catalogo.IdDoPiso(Perfil(pl));
			if (est.Atual == piso) { Avisar(pl, "você ja está na forma base."); return; }
			string deBase = est.Atual;
			est.Entrar(piso);
			AplicarForma(pl);
			Avisar(pl, "você volta ao normal.");
			AnunciarForma(pl, deBase, piso, estreia: false);
			return;
		}

		// (2026-12-06, o pedido 301) DE MACACO GIGANTE O ATALHO TAMBEM NAO ENTRA: ele chama o `est.Entrar` direto, sem o `Avaliar`, e punha a
		// forma por cima da fera (medido em 2026-12-06).
		if (FeraRecusaAForma(pl)) return;

		FormaDef? d = FormaDoNumeroG4(n, est, Perfil(pl));
		if (d == null)
		{
			Avisar(pl, $"'{arg}' não e uma forma sua. Peça a lista com DirectSSJ sem numero.");
			return;
		}

		if (d.Id == est.Atual) { Avisar(pl, "você ja está nessa forma."); return; }   // `if(usr.ssj==SSJchoice) return`

		// O NOME DERIVADO UMA VEZ, no topo: as cinco frases abaixo falam da mesma forma, e o livro de
		// maestrias e o mesmo em todas elas. Ver `Catalogo.NomeDe(FormaDef, Maestrias)`.
		string nome = Catalogo.NomeDe(d, est.Maestria);

		// --- os testes, um a um, SEM o de ordem ----------------------------
		if (pl.Ficha.KO || EhCadaver(pl)) { Avisar(pl, "não da, caido."); return; }

		if (!est.JaViuAEstreia(d.Id))
		{
			// A RECUSA SEPARA OS DOIS CASOS porque eles pedem coisas diferentes do jogador. Quem tem a
			// forma LIBERADA e nunca a viu (o SSJ4 aberto pelo Oozaru Dourado) nao esta faltando
			// requisito nenhum -- ele so precisa subir uma vez pela tecla, e ai o atalho abre pra
			// sempre. Mandar esse jogador "subir a escada" sem dizer que a porta ja e dele seria a
			// mesma economia de tempo perdida da mensagem do SSJ4 no `Avaliar`.
			// MESMO FUNIL DAS RECUSAS DA ESCADA (`GameServer.Formas.PorQueNao`): o atalho de admin e a
			// tecla C falam da MESMA forma, e chama-la de dois jeitos faria o jogador achar que sao
			// duas. Ver `Catalogo.NomeDe`.
			Avisar(pl, est.Despertou(d.Id)
				? $"{nome} ja e seu, mas você nunca esteve nele: suba ate ele uma vez pela "
					+ "transformacao normal (o atalho nao substitui a primeira vez)."
				: $"você nunca despertou {nome} -- o atalho so leva aonde você ja chegou pela escada.");
			return;
		}

		string anteriorNome = Catalogo.Anterior(d) is { } ant
			? Catalogo.NomeDe(ant, est.Maestria) : "a forma anterior";
		if (d.PedeMaestria > 0 && est.Maestria.De(Catalogo.IdAnterior(d)) < d.PedeMaestria)
		{
			Avisar(pl, $"{nome} pede {d.PedeMaestria:0}% de maestria em {anteriorNome} "
					 + $"(você tem {est.Maestria.De(Catalogo.IdAnterior(d)):0.#}%).");
			return;
		}
		if (d.PortaBp > 0 && pl.Ficha.BP < (est.Limiares?.Porta(d) is > 0 and var lp ? lp : d.PortaBp))
		{
			// SEM NUMERO -- mesmo motivo de `GameServer.Formas.cs`: o limiar e sorteado por
			// personagem, e a mensagem de erro estava devolvendo de graca o que a aba Forms
			// acabou de tirar da tela.
			//
			// E O LIMIAR AQUI E O PESSOAL. Antes esta linha comparava com `d.PortaBp`, o valor de
			// FABRICA, enquanto a escada normal comparava com o sorteado -- entao o atalho de
			// admin recusava (ou aceitava) em um numero diferente do caminho normal.
			Avisar(pl, $"{nome} ainda está além do seu alcance.");
			return;
		}

		double fracaoKi = pl.Ficha.MaxKi > 0 ? pl.Ficha.Ki / pl.Ficha.MaxKi : 1;
		if (fracaoKi < 0.1) { Avisar(pl, "Ki baixo demais pra sustentar a forma."); return; }

		string anterior = est.Atual;
		// O `estreia: false` la embaixo e VERDADE GARANTIDA pela guarda `JaViuAEstreia`: so chega aqui
		// forma cuja cena ja rolou, entao este `Entrar` devolve false sempre. Descartar o retorno e
		// deliberado -- se um dia a guarda afrouxar, o certo e passar o retorno pro `AnunciarForma` e
		// nao cravar o `false`.
		est.Entrar(d.Id);
		AplicarForma(pl);

		// O MESMO `nome` DAS RECUSAS, e ele continua valendo depois do `Entrar`: entrar numa forma nao
		// mexe na maestria dela (quem a move e o `TickDaForma`), entao o texto do sucesso e o do erro
		// chamam a forma pelo mesmo nome. E esse nome e o mesmo que o `AnunciarForma` da linha seguinte
		// manda pro cliente no bit `dominada`.
		Avisar(pl, $"{nome} (x{MultiplicadorDaForma(pl):0.##}).");   // com o fator do cargo, como o `ssjBuff`
		AnunciarForma(pl, anterior, d.Id, estreia: false);
		GD.Print($"[server] {pl.Name}: DIRETO {anterior} -> {d.Id}");
	}

	/// <summary>
	/// O numero do DM -> o degrau do port.
	///
	/// O 1.5 E UM PRA DOIS. No DM ha UM ultra ("1.5 is USSJ"); este port partiu aquele degrau em
	/// dois grades (2 e 3), que abrem com maestrias diferentes no SSJ1. Entao o 1.5 leva ao MELHOR
	/// dos dois que ja estiver despertado -- que e o que a pessoa quis dizer ao pedir "o ultra": o
	/// mais forte a que ela tem direito.
	///
	/// ============================ E ISSO AGORA VALE PRA TODA LINHA ============================
	/// Era um `switch` de cinco casos escrito a mao, e com nove linhas de transformacao ele seria
	/// ambiguo: o "3" e o SSJ3, o Legendary Super Saiyajin ou o LSSJ2 do Primal? A resposta e "o
	/// da SUA linha", e ela sai sozinha filtrando pelo perfil -- o mesmo filtro que a escada normal
	/// usa, entao os dois caminhos nao podem discordar.
	/// =====================================================================================
	/// </summary>
	private static FormaDef? FormaDoNumeroG4(double n, EstadoDeForma est, PerfilDeFormas perfil)
	{
		HashSet<LinhaDeForma> abertas = Catalogo.LinhasAbertas(perfil);
		FormaDef? melhor = null;
		foreach (FormaDef d in Catalogo.Todas)
		{
			if (d.NumeroDm != n || d.Id == Catalogo.IdBase) continue;
			// ESTE FICA EM `Despertou` DE PROPOSITO, e e a unica das tres leituras que nao virou
			// estreia. Aqui nao se decide nada: traduz-se o numero que o jogador digitou na forma que
			// ele quis dizer. Filtrar pela estreia faria o SSJ4 recem-liberado sumir do mapa e o
			// jogador ouviria "'4' nao e uma forma sua" um minuto depois de o jogo lhe dizer que o
			// SSJ4 esta ao alcance dele. Quem recusa e a guarda, e ela recusa DIZENDO o que falta.
			if (!abertas.Contains(d.Linha) || !est.Despertou(d.Id)) continue;
			if (melhor == null || d.Ordem > melhor.Ordem) melhor = d;
		}
		return melhor;
	}

	private void ListarFormasDiretasG4(ServerPlayer pl, EstadoDeForma est, bool diluido)
	{
		PerfilDeFormas perfil = Perfil(pl);
		HashSet<LinhaDeForma> abertas = Catalogo.LinhasAbertas(perfil);
		var formas = new List<(FormaDef D, string Nome, string Marca)>();
		foreach (FormaDef d in Catalogo.Todas)
		{
			// SO O QUE TEM NUMERO DO DM. As formas que o original nao numerava (as divinas moram em
			// `god_form_mult`, nao no `mob/var/ssj`) nao entram no atalho -- inventar um numero pra
			// elas seria criar protocolo que o BYOND nao tem.
			if (d.NumeroDm < 0 || d.Id == Catalogo.IdBase) continue;
			if (!abertas.Contains(d.Linha) || !est.Despertou(d.Id)) continue;

			double porta = est.Limiares?.Porta(d) is > 0 and var lp ? lp : d.PortaBp;
			bool ok = (d.PortaBp <= 0 || pl.Ficha.BP >= porta)
					  && (d.PedeMaestria <= 0 || est.Maestria.De(Catalogo.IdAnterior(d)) >= d.PedeMaestria);

			// A FORMA LIBERADA E NUNCA VISTA APARECE NA LISTA, MARCADA -- ela nao some. Some seria dizer
			// que ela nao e dele, e ela e (ver o cabecalho: o SSJ4 chega liberado pelo Oozaru Dourado).
			// O marcador usa o mesmo formato do "(requisito nao cumprido)" que ja existia e vem ANTES
			// dele na escolha porque e o que o jogador tem que resolver primeiro: sem a primeira
			// subida, cumprir BP e maestria nao abre o atalho.
			string marca = !est.JaViuAEstreia(d.Id) ? " (suba ate ele uma vez pela escada)"
						 : ok ? "" : " (requisito nao cumprido)";
			// PELO FUNIL: esta lista e o menu do atalho, e o nome e o que o jogador le no botao da janela (2026-12-07, o pedido 312: o
			// numero nao se digita mais, vai no pedido do botao). Se a aba Formas chama de "Grade 4" e a janela chama de "Super Saiyajin",
			// ele procura na janela uma forma que a aba prometeu e nao acha.
			formas.Add((d, Catalogo.NomeDe(d, est.Maestria), marca));
		}

		if (formas.Count == 0)
		{
			Avisar(pl, "você ainda não despertou nenhuma forma -- suba a escada uma vez e o atalho abre.");
			return;
		}
		Avisar(pl, $"formas ao seu alcance: 0=base, {string.Join(", ", formas.Select(x => $"{x.D.NumeroDm:0.#}={x.Nome}{x.Marca}"))}");
		Avisar(pl, $"agora: {est.Def?.Nome ?? "base"}, x{MultiplicadorDaForma(pl):0.##}.");   // idem: uma conta so pro numero que aparece

		// (2026-12-07, o pedido 312) A JANELA: uma opcao por NUMERO do DM, e nao por forma -- o Grade 2 e o Grade 3 sao os dois 1.5, e o
		// numero leva ao melhor despertado (`FormaDoNumeroG4`). O rotulo e o da forma que essa mesma funcao escolhe, pra o botao nao
		// prometer um e entregar outro. O numero vai INVARIANTE (o parse daqui e invariante; "1,5" nao seria lido).
		List<OpcaoDeTecnica> opcoes = [OpcaoDeTecnica.Simples("base", "", "DirectSSJ:0")];
		foreach (double n in formas.Select(x => x.D.NumeroDm).Distinct())
		{
			(FormaDef D, string Nome, string Marca) f = formas.Find(x => x.D == FormaDoNumeroG4(n, est, perfil));
			opcoes.Add(OpcaoDeTecnica.Simples(f.Nome, f.Marca.Trim(), "DirectSSJ:" + n.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
		}
		MandarEscolhaDeTecnica(pl, new EscolhaDeTecnica("DirectSSJ", "Transformacao Direta", "", false, opcoes));
	}

	// =====================================================================
	// MAGIC WORDS -- Magic.dm:107
	// =====================================================================
	/// <summary>Os dez slots do `preset_words` do DM. O numero e literal: `if("Ten")` e o ultimo.</summary>
	private const int FrasesG4 = 10;

	/// <summary>
	/// O MENU DAS FRASES. Nao e combate nem magia: e conforto de quem interpreta.
	///
	/// A IDEIA DO DM E BOA E ESTA INTEIRA AQUI: guardar ate dez falas usadas o tempo todo (o grito
	/// da tecnica, a saudacao do clã, o encerramento do ritual) e disparar cada uma com um comando
	/// so, em vez de redigitar. O `reinitialize_words()` de la cria um verb `Phrase_N` pra cada
	/// slot preenchido; aqui os dez atalhos ja existem e simplesmente nao respondem quando o slot
	/// esta vazio -- mesmo efeito, sem criar e destruir verb a cada edicao.
	///
	/// FICOU DE FORA o resto do menu do DM, que e de um sistema que o port nao tem: "Toggle
	/// Ritual Words" e o `word_power` (a voz carregando poder magico), "View Known Words" e "View
	/// Known Ritual Words" (o indice de palavras de poder aprendidas, `known_words` /
	/// `p_spell_index`). Nada disso existe sem o sistema de magia; o que da pra portar hoje sao as
	/// frases, e sao elas que estao aqui.
	///
	/// AS FRASES NAO ATRAVESSAM O LOGOUT, e isso e limite de escopo e nao decisao: guardar exige
	/// um campo no `CharacterSave`, que e arquivo compartilhado com o resto do port.
	/// </summary>
	private void PalavrasMagicasG4(ServerPlayer pl, string arg)
	{
		string[] minhas = FrasesDeG4(pl.Id);

		if (arg.Length == 0)
		{
			for (int i = 0; i < FrasesG4; i++)
				Avisar(pl, $"  {i + 1}: {(minhas[i].Length == 0 ? "(vazia)" : minhas[i])}");
			// (2026-12-07, o pedido 312) A JANELA: gravar cada slot (a caixa ja vem com a frase de agora; gravar vazio apaga, como
			// sempre) e dizer cada frase gravada. A frase e do jogador: vai crua, sem tradutor.
			List<OpcaoDeTecnica> opcoes = [];
			for (int i = 1; i <= FrasesG4; i++)
			{
				string gravada = minhas[i - 1];
				opcoes.Add(OpcaoDeTecnica.ComTexto(string.Format("Gravar a frase {0}", i), gravada.Length == 0 ? "(vazia)" : gravada,
												   "Magic_Words:" + i + ":", string.Format("o que a frase {0} diz?", i), gravada,
												   detalheCru: gravada.Length > 0));
				if (gravada.Length > 0) opcoes.Add(OpcaoDeTecnica.Simples(string.Format("Dizer a frase {0}", i), gravada, "Phrase_" + i, detalheCru: true));
			}
			MandarEscolhaDeTecnica(pl, new EscolhaDeTecnica("Magic_Words", "Palavras Magicas", "Grave uma frase, ou diga uma que já está gravada.", false, opcoes));
			return;
		}

		int corte = arg.IndexOf(':');
		string numero = corte < 0 ? arg : arg[..corte];
		string frase = corte < 0 ? "" : arg[(corte + 1)..];

		if (!int.TryParse(numero.Trim(), out int slot) || slot < 1 || slot > FrasesG4)
		{
			Avisar(pl, $"o numero da frase vai de 1 a {FrasesG4}.");
			return;
		}

		// APAGAR E GRAVAR VAZIO, como no DM: la o `reinitialize_words()` so cria o verb pros
		// slots com texto, entao apagar o texto e o jeito de tirar o atalho.
		if (corte < 0 || frase.Trim().Length == 0)
		{
			minhas[slot - 1] = "";
			Avisar(pl, $"frase {slot} apagada.");
			return;
		}

		if (frase.Length > Protocol.MaxFala) frase = frase[..Protocol.MaxFala];
		frase = frase.Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ').Trim();

		minhas[slot - 1] = frase;
		Avisar(pl, $"frase {slot} gravada: '{frase}'.");   // (2026-12-07, o pedido 312) diz-se pela janela, e nao mais digitando
	}

	/// <summary>Dispara uma das dez. E fala de verdade: passa pelo mesmo alcance e pela mesma freada.</summary>
	private void DizerFraseG4(ServerPlayer pl, string verbo)
	{
		if (!int.TryParse(verbo["Phrase_".Length..], out int slot) || slot < 1 || slot > FrasesG4)
		{
			Avisar(pl, $"frase invalida -- vao de Phrase_1 a Phrase_{FrasesG4}.");
			return;
		}

		string[] minhas = FrasesDeG4(pl.Id);
		string frase = minhas[slot - 1];
		if (frase.Length == 0)
		{
			Avisar(pl, $"a frase {slot} está vazia: grave pela janela de Palavras Magicas.");   // (2026-12-07, o pedido 312)
			return;
		}

		// PELO CANAL DE FALA NORMAL, nao por um canal proprio: uma frase gravada e uma frase dita,
		// e quem ouve tem que ouvir do mesmo jeito. Isso tambem herda de graca o "!" que vira
		// grito e a freada de 400 ms -- que e justamente o freio que um atalho de fala precisa.
		// (2026-12-07, o pedido 312) ...menos o mute do admin, que o `Falar` nao confere (quem confere e o `case C2S.Chat`): a janela deu
		// caminho de clique a esta frase.
		if (EstaCalado(pl)) { Avisar(pl, "você está silenciado."); return; }   // nem diz a frase gravada
		Falar(pl, Protocol.Fala.Diz, frase);
	}

	private string[] FrasesDeG4(int id)
	{
		if (!_frasesG4.TryGetValue(id, out string[]? v))
		{
			v = new string[FrasesG4];
			for (int i = 0; i < FrasesG4; i++) v[i] = "";
			_frasesG4[id] = v;
		}
		return v;
	}

	/// <summary>
	/// QUEM SAIU LEVA O ESTADO DELE JUNTO -- inscrito no `EsquecerTecnicas`. As tres recargas, o
	/// ponto cravado no tempo e as dez frases: nenhum vai pro disco, e as frases em especial nao
	/// podem ser herdadas pelo proximo dono do id -- sao a voz de outra pessoa.
	/// </summary>
	private void EsquecerG4(int id)
	{
		_prontoTelepatiaG4.Remove(id);
		_saltoPronto.Remove(id);
		_prontoSuccaoG4.Remove(id);
		_pontoCronoG4.Remove(id);
		_frasesG4.Remove(id);
	}

	// =====================================================================
	// AJUDANTES
	// =====================================================================
	/// <summary>
	/// PUXA UM CORPO pra uma zona e uma posicao -- o `loc = locate(x,y,z)` do DM.
	///
	/// Sao dois caminhos porque sao dois problemas: mudar de zona reescreve a lista de interesse
	/// e manda o mundo novo (e disso o <see cref="MoveToZone"/> ja cuida); mexer dentro da MESMA
	/// zona precisa so avisar o dono, senao o cliente dele continua desenhando o personagem onde
	/// estava e a proxima validacao de passo o puxa de volta.
	/// </summary>
	private void PuxarParaG4(ServerPlayer quem, ZoneKey zona, Vec2 pos)
	{
		if (!quem.Zone.Equals(zona)) { MoveToZone(quem.Id, zona, pos); return; }

		// UM SEGUNDO de janela, e nao meio: o puxao vem de OUTRA tecnica (a volta no tempo), e o
		// cliente do puxado nao tinha como esperar por ele.
		CravarPosicao(quem, pos, janelaMs: 1000);
	}
}
