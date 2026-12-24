using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--sentidosteste` -- O SENSE E O VISOR PELO FUNIL DO SERVIDOR.
///
/// ============================ O QUE ELA MEDE, E POR QUE CADA PARTE ============================
///   1. (2026-10-18) OS CINCO NIVEIS do Sense (`SenseEmNiveis`) -- campo de visao, regiao, planeta, sistema e universo -- e quem fica de
///      fora de cada um: o escondido, o Android, o piso de 5 de BP, o NPC (so ate a regiao; de longe, so jogador e chefe); o nome so de
///      quem se conhece; o poder RELATIVO (e nunca o absoluto); o rumo do `get_dir`; o piso da arvore da Mente; e como a skill sobe;
///   2. (2026-12-20, o pedido 476) O VISOR com G, separado da aba Sense. Mapa inteiro, NPC, jogador e bicho.
///   3. O SIGILO NO FIO: os dois pacotes abertos pelos leitores do cliente. No Sense todo BP e NaN, no visor vai
///      o numero; nenhum byte sobrando. E a familia que a INJECAO tem que derrubar (um BP absoluto
///      escrito no ramo do Sense de `GameServer.Sentidos.cs` a deixa vermelha);
///   4. O REENVIO: a 1 Hz, so pra quem sente, e so quando a lista muda.
///   5. (2026-10-18) O TETO DO SCOUTER E O KI DIVINO -- `GameServer.SentidosDivinoTeste.cs`;
///   6. (2026-10-19) O ANDROIDE NAO TEM KI: os dois tipos do jogador e o NPC da saga do Cell, fora do Sense e do scouter --
///      `GameServer.SentidosAndroideTeste.cs`.
///   7. (2026-10-24) O SENSE NO NIVEL 4 SENTE O PROPRIO PODER: sem scouter, a ficha do dono leva o BP e o expresso, e as frases do proprio
///      poder dizem o numero; no nivel 3 nao; o poder dos outros continua so no scouter. Contra-exemplo `SenseNaoSenteOProprioDeTeste`.
///
/// CORPOS FORJADOS, sem cliente, como as bancadas vizinhas (`ForjarComSkills`, `CorredorLivre`); cada um
/// com a PROPRIA conta, porque "conhecido" e por assinatura e a forja de projetil da a mesma conta a todos.
/// Roda no boot, sem janela, e o servidor CONTINUA DE PE depois dela (como a `--menteskills`): quem o
/// derruba e o `testar-os-sentidos.bat`, que vigia o log ate o placar aparecer e mata SO o PID que subiu.
/// (Um `GetTree().Quit()` daqui de dentro do boot nao fechou o processo na primeira rodada -- o boot
/// segue, povoa o mundo e abre a porta -- entao nao ha "fechar sozinha": ha o placar, e o .bat.)
/// ==============================================================================================
///
///     Godot --headless --path . --host --rede 7996 --sentidosteste
/// </summary>
public partial class GameServer
{
	private int _snOk, _snFalhou;

	private void AfirmarSn(string oque, bool passou, string detalhe = "")
	{
		if (passou) { _snOk++; GD.Print($"[sentidos]   OK    {oque}"); return; }
		_snFalhou++;
		GD.PrintErr($"[sentidos]   FALHA {oque}   {detalhe}");
	}

	private const string StSense = "/datum/skill/sense";
	private const string StBasicAwareness = "/datum/skill/mind/Basic_Ki_Awareness";

	public void RodarBancadaDosSentidos()
	{
		_snOk = _snFalhou = 0;
		GD.Print("[sentidos] ================ O SENSE E O VISOR: ALCANCES, IDENTIDADE, SIGILO E REENVIO ================");
		if (_skills == null)
		{
			AfirmarSn("o catalogo de skills carregou", false);
			GD.Print($"[sentidos] ================ {_snOk} passaram, {_snFalhou} falharam ================");
			return;
		}

		_pjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDeProjetil);
		List<(int, NetDataWriter)>? escutaAnterior = EscutaDeSentidos;
		try
		{
			OsAlcancesDoSense();
			LimparTudoDaBancada();   // o visor le a zona INTEIRA: os corpos da familia anterior entrariam nele
			OScouterLeExato();
			LimparTudoDaBancada();
			OVisorNoFio();
			LimparTudoDaBancada();
			OSigiloNoFio();
			LimparTudoDaBancada();
			OReenvioSoNaMudanca();
			LimparTudoDaBancada();
			OScouterTemTetoEKiDivino();   // (2026-10-18) ver `GameServer.SentidosDivinoTeste.cs`
			LimparTudoDaBancada();
			OsAndroidesSemKi();   // (2026-10-19) ver `GameServer.SentidosAndroideTeste.cs`
			LimparTudoDaBancada();
			OSenseSenteOProprioPoder();   // (2026-10-24) a familia 7, logo abaixo
		}
		catch (Exception e)
		{
			_snFalhou++;
			GD.PrintErr($"[sentidos]   FALHA a bancada rodou inteira   {e}");
		}
		finally
		{
			EscutaDeSentidos = escutaAnterior;
			LimparTudoDaBancada();
		}

		// O PLACAR E A ULTIMA LINHA, e e ela que o `.bat` espera: a partir daqui o processo e dele.
		GD.Print($"[sentidos] ================ {_snOk} passaram, {_snFalhou} falharam ================");
	}

	// =====================================================================
	// 7. (2026-10-24) O SENSE NO NIVEL 4 SENTE O PROPRIO PODER
	// =====================================================================
	/// <summary>
	/// O dono: *"faça com quem tenha sense lvl 4 ou mais consiga sentir o PROPRIO bp sem scouter, nao o bp dos outros"*. Pelas funcoes de
	/// producao (`FichaVisivel`, `ScouterMostra`), num corpo SEM scouter e com o piso da arvore da Mente fora da conta: no nivel 3 (o planeta)
	/// a ficha continua sem o proprio BP; no 4 (o sistema) e no 5 (o universo) ela leva os dois numeros, e a frase do proprio poder diz o
	/// numero -- a de outro corpo, nao. O defeito devolve o jogo de antes.
	/// </summary>
	private void OSenseSenteOProprioPoder()
	{
		GD.Print("[sentidos] -- 7) O SENSE NO NIVEL 4 SENTE O PROPRIO PODER, SEM SCOUTER; O DOS OUTROS NAO (dono, 2026-10-24)");
		const string sense = Jandirus.Core.Skills.SenseEmNiveis.Path;
		Vec2 c = CorredorLivre(28);
		ServerPlayer eu = StCorpo("Sentinela", c, 40_000, sense: true);
		ServerPlayer outro = StCorpo("Outro", Em(c, 2, 0), 70_000);
		eu.Ficha.kiawarenessskill = 0;   // o piso da arvore da Mente fora da conta: o nivel e o da skill
		eu.Niveis.Por(sense, Jandirus.Core.Skills.SenseEmNiveis.Planeta);
		SheetState no3 = FichaVisivel(eu);
		AfirmarSn("no nivel 3 (o planeta), sem scouter, a ficha do dono continua SEM o proprio BP (NaN nos dois)",
				  TemSense(eu) && !TemScouter(eu) && NivelDoSense(eu) == 3 && double.IsNaN(no3.BP) && double.IsNaN(no3.ExpressedBP),
				  $"nivel {NivelDoSense(eu)}, scouter {TemScouter(eu)}, BP {no3.BP}, expresso {no3.ExpressedBP}");

		eu.Niveis.Por(sense, Jandirus.Core.Skills.SenseEmNiveis.Sistema);
		SheetState no4 = FichaVisivel(eu);
		AfirmarSn("**O SENSE NO NIVEL 4 SENTE O PROPRIO PODER** (dono, 2026-10-24): sem scouter, a ficha do dono leva o BP e o expresso, inteiros",
				  NivelDoSense(eu) == 4 && no4.BP == eu.Ficha.BP && no4.ExpressedBP == eu.Ficha.expressedBP,
				  $"nivel {NivelDoSense(eu)}, BP {no4.BP} (de {eu.Ficha.BP}), expresso {no4.ExpressedBP} (de {eu.Ficha.expressedBP})");
		AfirmarSn("**...E A FRASE DO PROPRIO PODER DIZ O NUMERO** (o View Session, os desejos): `ScouterMostra` com o dono no lugar do leitor",
				  ScouterMostra(eu, eu, eu.Ficha.BP));
		AfirmarSn("...e o poder DOS OUTROS continua so no scouter: a frase com o numero de outro corpo nao sai",
				  !ScouterMostra(eu, outro, outro.Ficha.BP));

		SenseNaoSenteOProprioDeTeste = true;
		try
		{
			SheetState semRegra = FichaVisivel(eu);
			AfirmarSn("   (defeito injetado: `SenseNaoSenteOProprioDeTeste`, o jogo de antes) no nivel 4 a ficha volta sem o proprio BP e a frase sem o "
					  + "numero -- as reguas de cima REPROVAM",
					  double.IsNaN(semRegra.BP) && double.IsNaN(semRegra.ExpressedBP) && !ScouterMostra(eu, eu, eu.Ficha.BP));
		}
		finally { SenseNaoSenteOProprioDeTeste = false; }

		eu.Niveis.Por(sense, Jandirus.Core.Skills.SenseEmNiveis.Universo);
		SheetState no5 = FichaVisivel(eu);
		AfirmarSn("...e no nivel 5 (o universo) tambem: \"4 ou mais\"", NivelDoSense(eu) == 5 && no5.BP == eu.Ficha.BP,
				  $"nivel {NivelDoSense(eu)}, BP {no5.BP}");
	}

	// =====================================================================
	// OS CORPOS
	// =====================================================================
	/// <summary>
	/// Um corpo com identidade PROPRIA: o `Forjar` de projetil da a conta "bancada_projetil" a todos, e
	/// como a assinatura sai de conta+slot, todos seriam a MESMA pessoa pro convivio -- conhecer um seria
	/// conhecer todos. `sense` poe a skill no livro e acende o bit, como a compra e o login fazem.
	/// </summary>
	private ServerPlayer StCorpo(string nome, Vec2 onde, double bp, bool sense = false)
	{
		ServerPlayer pl = ForjarComSkills(nome, onde, bp, skills: sense ? [StSense] : null);
		pl.Conta = "bancada_sentidos_" + nome.ToLowerInvariant().Replace(' ', '_');
		if (sense) AplicarPoderes(pl);
		return pl;
	}

	/// <summary>O mesmo corpo, posto NOUTRA zona (a galaxia): sai da lista da Terra e entra na do lugar pedido.</summary>
	private ServerPlayer StCorpoEm(string nome, string zona, double bp)
	{
		ServerPlayer pl = StCorpo(nome, new Vec2(ZoneCollision.TileSize * 10 + 16, ZoneCollision.TileSize * 10 + 16), bp);
		ZoneList(pl.Zone.Hash).Remove(pl);
		pl.Zone = ZoneKey.Premade(zona);
		ZoneList(pl.Zone.Hash).Add(pl);
		return pl;
	}

	private static Vec2 Em(Vec2 c, int tilesX, int tilesY) =>
		c + new Vec2(tilesX * ZoneCollision.TileSize, tilesY * ZoneCollision.TileSize);

	/// <summary>Acha a presenca de um corpo na lista: pela assinatura (desconhecido) ou pelo nome (conhecido).</summary>
	private static Protocol.PresencaState? Acha(List<Protocol.PresencaState> lista, ServerPlayer pl)
	{
		foreach (Protocol.PresencaState p in lista)
		{
			if (p.Assinatura.Length > 0 && p.Assinatura == pl.Assinatura) return p;
			if (p.Nome.Length > 0 && p.Nome == pl.Name) return p;
		}
		return null;
	}

	private static string Nomes(List<Protocol.PresencaState> lista) =>
		string.Join(", ", lista.Select(p => (p.Nome.Length > 0 ? p.Nome : "???" + (p.Assinatura.Length > 0 ? $"({p.Assinatura})" : ""))
										   + $"[a{p.Alcance} d{p.Distancia} r{Protocol.NomeDoRumo(p.Rumo)} {p.PoderRelativo}% bp={p.Bp}]"));

	// =====================================================================
	// 1) OS CINCO NIVEIS DO SENSE (dono, 2026-10-18)
	// =====================================================================
	private void OsAlcancesDoSense()
	{
		GD.Print("[sentidos] -- 1) OS CINCO NIVEIS DO SENSE (dono, 2026-10-18), e quem fica de fora de cada um");
		const string sense = Jandirus.Core.Skills.SenseEmNiveis.Path;
		Vec2 c = CorredorLivre(28);
		ServerPlayer eu = StCorpo("Vidente", c, 10_000, sense: true);
		ServerPlayer perto = StCorpo("Perto", Em(c, 5, 0), 8_500);
		ServerPlayer longe = StCorpo("Longe", Em(c, 20, 0), 12_000);
		ServerPlayer distante = StCorpo("Distante", Em(c, 80, 0), 9_000);
		ServerPlayer escondido = StCorpo("Escondido", Em(c, 2, 0), 9_000);
		escondido.Ficha.isconcealed = true;
		ServerPlayer maquina = StCorpo("Maquina", Em(c, 3, 0), 9_000);
		maquina.Race = "Android";
		ServerPlayer fraco = StCorpo("Fraco", Em(c, 4, 0), 1);
		ServerPlayer amigo = StCorpo("Amigo", Em(c, 6, 0), 9_500);
		ServerPlayer diagonal = StCorpo("Diagonal", Em(c, -3, -3), 7_000);
		ServerPlayer tita = StCorpoEm("Tita", "Namek", 6_000_000);
		ServerPlayer forte = StCorpoEm("Forte", "Namek", 100_000);
		// NO ESPACO, PERTO DA TERRA: o mesmo sistema estelar dela (cada pre-feito ancora o seu, e um sistema cabe inteiro na celula dele).
		PlanetaNoEspaco terraNoEspaco = Espaco.PreFeitos().First(p => string.Equals(p.Nome, "Earth", StringComparison.OrdinalIgnoreCase));
		ServerPlayer astronauta = StCorpo("Astronauta", c, 9_000);
		ZoneList(astronauta.Zone.Hash).Remove(astronauta);
		astronauta.Zone = ZonaDoEspaco;
		astronauta.Pos = terraNoEspaco.Pos + new Vec2((float)terraNoEspaco.Raio * 2, 0);
		ZoneList(astronauta.Zone.Hash).Add(astronauta);
		eu.Social.Fotografar(amigo.Assinatura, amigo.Name, amigo.Race, "Male", 25, NowMs());

		AfirmarSn("preparo: o Vidente tem `Poder.Sense` (a skill no livro acende o bit), nao tem scouter, e a Sense tem cinco niveis no catalogo",
				  TemSense(eu) && !TemScouter(eu) && _skills!.Get(sense)?.MaxNivel == Jandirus.Core.Skills.SenseEmNiveis.NivelMaximo,
				  $"max {_skills!.Get(sense)?.MaxNivel}");
		AfirmarSn("preparo: o Fraco expressa 5 de BP ou menos (o piso do DM)",
				  fraco.Ficha.expressedBP <= BpMinimoSentivel, $"{fraco.Ficha.expressedBP:0.##}");
		AfirmarSn("preparo: cada corpo tem a propria assinatura, e o Vidente conhece SO o Amigo",
				  amigo.Assinatura != perto.Assinatura && eu.Social.Conhece(amigo.Assinatura) && !eu.Social.Conhece(perto.Assinatura));
		AfirmarSn("preparo: o Astronauta esta no espaco, no sistema da Terra; Namek e outro sistema",
				  SistemaDe(astronauta) is { } sa && SistemaDe(eu) is { } se && sa == se && SistemaDe(tita) is { } sn && sn != se, "");

		List<Protocol.PresencaState> NoNivel(int n)
		{
			eu.Niveis.Por(sense, n);
			return SentidosDe(eu);
		}

		// ---- NIVEL 1: O CAMPO DE VISAO (e o 0, a skill comprada e nao treinada) ----
		List<Protocol.PresencaState> l0 = NoNivel(0);
		AfirmarSn("nivel 0 (a skill comprada, ainda nao treinada): sente como o 1 -- o Perto aparece, o Longe nao",
				  Acha(l0, perto) != null && Acha(l0, longe) == null && NivelDoSense(eu) == AlcanceVisao, Nomes(l0));
		List<Protocol.PresencaState> l1 = NoNivel(1);
		Protocol.PresencaState? pp = Acha(l1, perto);
		AfirmarSn("**NIVEL 1, O CAMPO DE VISAO**: o Perto (5 tiles) aparece, com o alcance 1", pp is { Alcance: AlcanceVisao }, Nomes(l1));
		AfirmarSn("...o Longe (20 tiles) NAO aparece: 15 e o limite (HtmlUI.dm:371)", Acha(l1, longe) == null, Nomes(l1));
		AfirmarSn("...o Escondido (isconcealed) NAO aparece (HtmlUI.dm:369)", Acha(l1, escondido) == null);
		AfirmarSn("...o Android NAO aparece (HtmlUI.dm:369)", Acha(l1, maquina) == null);
		AfirmarSn("...quem expressa <= 5 de BP NAO aparece (HtmlUI.dm:370)", Acha(l1, fraco) == null);
		AfirmarSn("...nem o Tita de outro planeta, nem o Astronauta do espaco", Acha(l1, tita) == null && Acha(l1, astronauta) == null);
		AfirmarSn("o desconhecido vem SEM nome e com a assinatura -- o \"??? (assinatura)\" do HtmlUI.dm:374",
				  pp is { Nome: "" } d && d.Assinatura == perto.Assinatura && d.Assinatura.Length == 10, $"{pp?.Nome}/{pp?.Assinatura}");
		AfirmarSn("o Amigo (fotografado no convivio) vem COM nome e sem assinatura",
				  Acha(l1, amigo) is { Nome: "Amigo", Assinatura: "" }, Nomes(l1));
		float esperado = (float)Math.Round(perto.Ficha.expressedBP / Math.Max(eu.Ficha.expressedBP, 1) * 100, MidpointRounding.AwayFromZero);
		AfirmarSn($"o poder e RELATIVO ao meu ({esperado}%), inteiro como o `round(x,1)` do DM",
				  pp is { } p1 && Math.Abs(p1.PoderRelativo - esperado) < 1e-6, $"{pp?.PoderRelativo}");
		AfirmarSn("...e nao e o BP absoluto do outro",
				  pp is { } p2 && Math.Abs(p2.PoderRelativo - perto.Ficha.expressedBP) > 1, $"{pp?.PoderRelativo} vs {perto.Ficha.expressedBP:0}");
		AfirmarSn("o BP absoluto vai como NaN (SemLeitura) em TODA presenca do modo Sense", l1.Count > 0 && l1.All(p => double.IsNaN(p.Bp)));
		AfirmarSn("a distancia e o `get_dist` (5 tiles) e o rumo e E", pp is { Distancia: 5, Rumo: 3 }, $"d{pp?.Distancia} r{pp?.Rumo}");
		Protocol.PresencaState? pd = Acha(l1, diagonal);
		AfirmarSn("o Diagonal (3 tiles a noroeste) vem com rumo NW e distancia 3 -- o `get_dir` junta os dois eixos, o `get_dist` e o maior deles",
				  pd is { Rumo: 8, Distancia: 3 }, $"d{pd?.Distancia} r{pd?.Rumo}");
		int iD = l1.FindIndex(p => p.Assinatura == diagonal.Assinatura), iP = l1.FindIndex(p => p.Assinatura == perto.Assinatura), iA = l1.FindIndex(p => p.Nome == "Amigo");
		AfirmarSn("a lista vem em ordem de distancia: Diagonal (3), Perto (5), Amigo (6)", iD >= 0 && iD < iP && iP < iA, Nomes(l1));

		// ---- NIVEL 2: A REGIAO (60 tiles), com NPC ----
		MoldeDeNpc? moldeComum = _moldes?.Todos.FirstOrDefault(m => !m.EhChefe);
		MoldeDeNpc? moldeChefe = _moldes?.Todos.FirstOrDefault(m => m.EhChefe);
		ServerPlayer? cidadao = null, povoLonge = null, chefeLonge = null, povoDeNamek = null, chefeDeNamek = null;
		ServerPlayer Npc(string nome, ServerPlayer corpo, MoldeDeNpc molde, ulong semente)
		{
			corpo.Papel = new PapelDeNpc(molde, semente);
			corpo.Conta = "";   // NPC: papel e sem conta, como o do mundo
			return corpo;
		}
		if (moldeComum != null && moldeChefe != null)
		{
			cidadao = Npc("Cidadao", StCorpo("Cidadao", Em(c, 18, 0), 9_000), moldeComum, 7);
			povoLonge = Npc("PovoLonge", StCorpo("PovoLonge", Em(c, 75, 0), 9_000), moldeComum, 8);
			chefeLonge = Npc("ChefeLonge", StCorpo("ChefeLonge", Em(c, 78, 0), 50_000), moldeChefe, 9);
			povoDeNamek = Npc("PovoDeNamek", StCorpoEm("PovoDeNamek", "Namek", 9_000), moldeComum, 10);
			chefeDeNamek = Npc("ChefeDeNamek", StCorpoEm("ChefeDeNamek", "Namek", 50_000), moldeChefe, 11);
		}
		AfirmarSn("preparo: o catalogo de NPCs tem molde comum e de chefe (os NPCs de cada alcance)", cidadao != null, "");
		List<Protocol.PresencaState> l2 = NoNivel(2);
		AfirmarSn("**NIVEL 2, A REGIAO**: o Longe (20 tiles) aparece, com o alcance 2, a 20 tiles a E",
				  Acha(l2, longe) is { Alcance: AlcanceRegiao, Distancia: 20, Rumo: 3 }, Nomes(l2));
		AfirmarSn("...o Perto continua com o alcance 1 (o mais perto vence, como o `shown |= D` do DM)", Acha(l2, perto) is { Alcance: AlcanceVisao });
		AfirmarSn("...e o NPC a 18 tiles TAMBEM (na regiao o NPC entra, com o nome dele)",
				  cidadao != null && l2.Any(p => p.Distancia == 18 && p.Alcance == AlcanceRegiao && p.Nome == "Cidadao"), Nomes(l2));
		AfirmarSn("...o Distante (80 tiles) NAO: 60 e o limite da regiao", Acha(l2, distante) == null, Nomes(l2));

		// ---- NIVEL 3: O PLANETA -- a zona inteira, so jogador e chefe ----
		List<Protocol.PresencaState> l3 = NoNivel(3);
		AfirmarSn("**NIVEL 3, O PLANETA**: o Distante (80 tiles) aparece, com o alcance 3, distancia e rumo",
				  Acha(l3, distante) is { Alcance: AlcancePlaneta, Distancia: 80, Rumo: 3 }, Nomes(l3));
		AfirmarSn("...o CHEFE a 78 tiles tambem, marcado como chefe -- e o POVO a 75 tiles NAO (alem da regiao, so jogador e chefe)",
				  chefeLonge != null && povoLonge != null && l3.Any(p => p.Distancia == 78 && p.Chefe && p.Alcance == AlcancePlaneta)
				  && !l3.Any(p => p.Distancia == 75), Nomes(l3));
		AfirmarSn("...e nada de fora da zona: nem o Astronauta, nem Namek", Acha(l3, astronauta) == null && Acha(l3, tita) == null, Nomes(l3));

		// ---- NIVEL 4: O SISTEMA ----
		List<Protocol.PresencaState> l4 = NoNivel(4);
		AfirmarSn("**NIVEL 4, O SISTEMA**: o Astronauta (no espaco, no sistema da Terra) aparece, com o alcance 4, o lugar e sem coordenada nem distancia",
				  Acha(l4, astronauta) is { Alcance: AlcanceSistema, X: -1, Y: -1, Distancia: Protocol.DistanciaDesconhecida } pa && pa.Zona.Length > 0,
				  Nomes(l4));
		AfirmarSn("...e Namek (outro sistema) ainda NAO", Acha(l4, tita) == null && Acha(l4, forte) == null, Nomes(l4));

		// ---- NIVEL 5: O UNIVERSO -- so jogadores e chefes ----
		List<Protocol.PresencaState> l5 = NoNivel(5);
		Protocol.PresencaState? pt = Acha(l5, tita);
		AfirmarSn("**NIVEL 5, O UNIVERSO**: o Tita de Namek aparece, com o alcance 5, o lugar e sem coordenada nem distancia",
				  pt is { Alcance: AlcanceUniverso, Zona: "Namek", X: -1, Y: -1, Distancia: Protocol.DistanciaDesconhecida }, Nomes(l5));
		AfirmarSn("...e o Forte (100 mil) tambem: o piso dos 5 milhoes da galaxia do DM saiu -- no universo o corte e jogador ou chefe",
				  Acha(l5, forte) is { Alcance: AlcanceUniverso }, Nomes(l5));
		AfirmarSn("**...SO JOGADORES E CHEFES** (*\"o player so vai sentir chefes e jogadores\"*): o chefe de Namek entra, o povo de Namek NAO",
				  chefeDeNamek != null && povoDeNamek != null && l5.Any(p => p.Chefe && p.Zona == "Namek") && !l5.Any(p => p.Nome == "PovoDeNamek"),
				  Nomes(l5));
		float esperadoTita = (float)Math.Round(tita.Ficha.BP / Math.Max(eu.Ficha.BP, 1) * 100, MidpointRounding.AwayFromZero);
		AfirmarSn("...o poder de longe e a razao dos BPs BASE (`D.BP/max(BP,1)`, a galaxia do DM, :393), nao dos expressos",
				  pt is { } t && Math.Abs(t.PoderRelativo - esperadoTita) < 1e-6, $"{pt?.PoderRelativo} vs {esperadoTita}");
		AfirmarSn("...e o BP absoluto continua NaN em todos os alcances", l5.Count >= 5 && l5.All(p => double.IsNaN(p.Bp)));
		SenseSemNiveisDeTeste = true;
		List<Protocol.PresencaState> semNiveis;
		try { semNiveis = SentidosDe(eu); }
		finally { SenseSemNiveisDeTeste = false; }
		AfirmarSn("   DEFEITO INJETADO (o Sense de antes, so pelo contador da Mente): no nivel 5 ele so ve o campo de visao -- a regua de cima reprovaria",
				  Acha(semNiveis, tita) == null && Acha(semNiveis, longe) == null && Acha(semNiveis, perto) != null, Nomes(semNiveis));

		// ---- (2026-10-31, o pedido 199) A SALA DO TEMPO E OUTRA DIMENSAO ----
		// O dono: *"n permita sentir o ki de pessoas dentro da sala do tempo usando sense mesmo ele em nivel 5, nem de dentro e nem pra fora da
		// sala do tempo"*. Um jogador na Sala da Terra (`Premade`) e um numa sala de planeta (a instancia `Interior` do mesmo mapa).
		void PorNaZona(ServerPlayer p, ZoneKey z)
		{
			ZoneList(p.Zone.Hash).Remove(p);
			p.Zone = z;
			ZoneList(p.Zone.Hash).Add(p);
		}
		ZoneKey salaDaTerra = ZoneKey.Premade(SalaDoTempo.Zona);
		ServerPlayer naSala = StCorpo("NaSala", c, 20_000);
		PorNaZona(naSala, salaDaTerra);
		ServerPlayer naSalaDePlaneta = StCorpo("NaSalaDePlaneta", c, 20_000);
		PorNaZona(naSalaDePlaneta, SalaDePlaneta.Interior(4242UL));
		List<Protocol.PresencaState> deFora = NoNivel(5);
		AfirmarSn("(o pedido 199) **DE FORA NAO SE SENTE QUEM ESTA NA SALA DO TEMPO**: no nivel 5 o Tita de Namek aparece -- e quem esta na Sala da Terra e numa sala de planeta NAO",
				  Acha(deFora, tita) != null && Acha(deFora, naSala) == null && Acha(deFora, naSalaDePlaneta) == null, Nomes(deFora));
		ZoneKey casaDoVidente = eu.Zone;
		PorNaZona(eu, salaDaTerra);
		List<Protocol.PresencaState> deDentro = NoNivel(5);
		AfirmarSn("(o pedido 199) **...E DE DENTRO DA SALA NAO SE SENTE NINGUEM DE FORA**: na Sala da Terra, no nivel 5, nem o Tita de Namek, nem o Perto que ficou na Terra, nem quem esta numa sala de planeta",
				  Acha(deDentro, tita) == null && Acha(deDentro, perto) == null && Acha(deDentro, naSalaDePlaneta) == null, Nomes(deDentro));
		AfirmarSn("(o pedido 199) ...e quem divide a MESMA sala continua se sentindo (a mesma zona, a mesma dimensao)",
				  Acha(deDentro, naSala) != null, Nomes(deDentro));
		List<Protocol.PresencaState> deDentroComDefeito, deForaComDefeito;
		SenseCruzaASalaDeTeste = true;
		try { deDentroComDefeito = NoNivel(5); }
		finally { SenseCruzaASalaDeTeste = false; }
		PorNaZona(eu, casaDoVidente);
		SenseCruzaASalaDeTeste = true;
		try { deForaComDefeito = NoNivel(5); }
		finally { SenseCruzaASalaDeTeste = false; }
		AfirmarSn("   DEFEITO INJETADO (o Sense atravessa a sala, o jogo de antes): de dentro o Tita de Namek volta a aparecer, e de fora os dois das salas -- as reguas de cima reprovariam",
				  Acha(deDentroComDefeito, tita) != null && Acha(deForaComDefeito, naSala) != null && Acha(deForaComDefeito, naSalaDePlaneta) != null,
				  $"de dentro: {Nomes(deDentroComDefeito)} || de fora: {Nomes(deForaComDefeito)}");

		// ---- (2026-11-02, o pedido 224) QUEM ESTA ABSORVIDO, COMO QUEM ESTA NA SALA ----
		// O dono: *"assim como sala do tempo n permita dar sense em quem esta absorvido e nem quem ta absorvido conseguir dar sense pra
		// fora"*. O absorvido esta no interior do Majin que o absorveu (`InteriorDoMajin.De`, uma zona por Majin): dois presos no mesmo
		// Majin, o Majin aqui fora, ao lado do Vidente, e um tripulante numa Capital Ship -- outro `Interior`, que nao e absorcao.
		ServerPlayer oMajin = StCorpo("OMajin", Em(c, 3, 2), 20_000);
		ZoneKey barriga = InteriorDoMajin.De(oMajin.Id);
		ServerPlayer absorvido = StCorpo("Absorvido", c, 20_000);
		PorNaZona(absorvido, barriga);
		ServerPlayer outroAbsorvido = StCorpo("OutroAbsorvido", Em(c, 3, 0), 20_000);
		PorNaZona(outroAbsorvido, barriga);
		ServerPlayer tripulante = StCorpo("Tripulante", c, 20_000);
		PorNaZona(tripulante, Jandirus.Core.Tech.NaveGrande.ZonaDoInterior(4243));
		List<Protocol.PresencaState> deForaDoMajin = NoNivel(5);
		AfirmarSn("(o pedido 224) **DE FORA NAO SE SENTE QUEM ESTA ABSORVIDO**: no nivel 5 o Tita de Namek e o proprio Majin aparecem -- e os dois absorvidos dentro dele NAO",
				  Acha(deForaDoMajin, tita) != null && Acha(deForaDoMajin, oMajin) != null
				  && Acha(deForaDoMajin, absorvido) == null && Acha(deForaDoMajin, outroAbsorvido) == null, Nomes(deForaDoMajin));
		AfirmarSn("(o pedido 224) ...e quem esta numa Capital Ship (outro interior, que nao e absorcao) continua sendo sentido",
				  Acha(deForaDoMajin, tripulante) != null, Nomes(deForaDoMajin));
		PorNaZona(eu, barriga);
		List<Protocol.PresencaState> deDentroDoMajin = NoNivel(5);
		AfirmarSn("(o pedido 224) **...E QUEM ESTA ABSORVIDO NAO SENTE PRA FORA**: dentro do Majin, no nivel 5, nem o Tita de Namek, nem o Perto que ficou na Terra, nem o proprio Majin, nem o tripulante",
				  Acha(deDentroDoMajin, tita) == null && Acha(deDentroDoMajin, perto) == null && Acha(deDentroDoMajin, oMajin) == null
				  && Acha(deDentroDoMajin, tripulante) == null, Nomes(deDentroDoMajin));
		AfirmarSn("(o pedido 224) ...e quem esta preso no MESMO Majin continua se sentindo (a mesma zona, como na mesma sala)",
				  Acha(deDentroDoMajin, absorvido) != null && Acha(deDentroDoMajin, outroAbsorvido) != null, Nomes(deDentroDoMajin));
		List<Protocol.PresencaState> deDentroDoMajinComDefeito, deForaDoMajinComDefeito;
		SenseCruzaOInteriorDeTeste = true;
		try { deDentroDoMajinComDefeito = NoNivel(5); }
		finally { SenseCruzaOInteriorDeTeste = false; }
		PorNaZona(eu, casaDoVidente);
		SenseCruzaOInteriorDeTeste = true;
		try { deForaDoMajinComDefeito = NoNivel(5); }
		finally { SenseCruzaOInteriorDeTeste = false; }
		AfirmarSn("   DEFEITO INJETADO (o Sense atravessa o corpo do Majin, o jogo de antes): de dentro o Tita de Namek volta a aparecer, e de fora os dois absorvidos -- as reguas de cima reprovariam",
				  Acha(deDentroDoMajinComDefeito, tita) != null && Acha(deForaDoMajinComDefeito, absorvido) != null
				  && Acha(deForaDoMajinComDefeito, outroAbsorvido) != null,
				  $"de dentro: {Nomes(deDentroDoMajinComDefeito)} || de fora: {Nomes(deForaDoMajinComDefeito)}");

		// ---- O PISO PELA ARVORE DA MENTE: Basic Ki Awareness no 100 escreve kiawarenessskill 20 -- pelo motor de niveis ----
		eu.Niveis.Por(sense, 1);
		eu.Livro.Dar(StBasicAwareness);
		eu.Niveis.Por(StBasicAwareness, 100);
		MnLogin(eu);
		eu.Niveis.Por(sense, 1);
		AfirmarSn("preparo: Basic Ki Awareness no nivel 100 escreve kiawarenessskill 20 (o motor de niveis, como a --arvoreteste prova)",
				  Math.Abs(eu.Ficha.kiawarenessskill - 20) < 1e-9, $"{eu.Ficha.kiawarenessskill}");
		List<Protocol.PresencaState> lm20 = SentidosDe(eu);
		AfirmarSn("O PISO DA ARVORE DA MENTE: com o Sense no nivel 1 e o contador em 20 (o segundo alcance do DM), ele sente o PLANETA",
				  NivelDoSense(eu) == AlcancePlaneta && Acha(lm20, distante) != null && Acha(lm20, astronauta) == null, Nomes(lm20));
		eu.Ficha.kiawarenessskill = PericiaDaGalaxia;
		List<Protocol.PresencaState> lm60 = SentidosDe(eu);
		AfirmarSn("...e com o contador em 60 (a galaxia do DM), o SISTEMA -- o universo so pelo nivel 5 da skill",
				  NivelDoSense(eu) == AlcanceSistema && Acha(lm60, astronauta) != null && Acha(lm60, tita) == null, Nomes(lm60));
		eu.Ficha.kiawarenessskill = 0;

		// ---- COMO SOBE: sozinha, com o tempo; o triplo meditando ----
		ServerPlayer aprendiz = StCorpo("Aprendiz", Em(c, 0, 12), 10_000, sense: true);
		double Ganho(bool meditando)
		{
			aprendiz.Niveis.Por(sense, 1, 0);
			var sorte = new Random(7);
			for (int i = 0; i < 400; i++)
				aprendiz.Niveis.Efetor(sorte, _skills!, aprendiz.Livro!, new Jandirus.Core.Skills.NiveisDeSkill.EstadoDoCorpo(meditando, false, false));
			return aprendiz.Niveis.Exp(sense);
		}
		double parado = Ganho(false), meditando = Ganho(true);
		AfirmarSn("COMO SOBE: sozinha, com o tempo (400 tiques parados rendem ~200 de exp, o `prob(50)`), e o TRIPLO meditando",
				  parado is > 150 and < 250 && meditando > 2.5 * parado && meditando < 3.5 * parado, $"parado {parado}, meditando {meditando}");
		aprendiz.Niveis.Por(sense, 1, Jandirus.Core.Skills.SenseEmNiveis.BarreiraInicial * Jandirus.Core.Skills.SenseEmNiveis.CrescimentoPorNivel - 1);
		var sorte2 = new Random(1);
		for (int i = 0; i < 50 && aprendiz.Niveis.Nivel(sense) < 2; i++)
			aprendiz.Niveis.Efetor(sorte2, _skills!, aprendiz.Livro!, new Jandirus.Core.Skills.NiveisDeSkill.EstadoDoCorpo(false, false, false));
		AfirmarSn("...e com a barreira do nivel 1 cheia (1000 x 3) ela sobe pro 2 -- a REGIAO", aprendiz.Niveis.Nivel(sense) == 2,
				  $"nivel {aprendiz.Niveis.Nivel(sense)}, exp {aprendiz.Niveis.Exp(sense)}");

		// ---- CONTRA-EXEMPLO: sem a skill nao ha lista ----
		ServerPlayer cego = StCorpo("Cego", Em(c, 8, 0), 10_000);
		var lc = SentidosDe(cego);
		AfirmarSn("CONTRA-EXEMPLO: um corpo sem a skill (e sem scouter) nao sente ninguem -- lista vazia, modo Sense",
				  lc.Count == 0 && !TemSense(cego), $"{lc.Count}");
	}

	// =====================================================================
	// 2) O SCOUTER
	// =====================================================================
	// (2026-12-20, o pedido 476) As outras bancadas de sigilo medem a mesma varredura do visor, agora pelo id.
	private List<Protocol.LeituraScouter> LeiturasSn(ServerPlayer eu)
	{
		var lista = new List<Protocol.LeituraScouter>();
		LerNoScouter(eu, lista);
		return lista;
	}

	private static Protocol.LeituraScouter? Acha(List<Protocol.LeituraScouter> lista, ServerPlayer pl)
	{
		foreach (var leitura in lista) if (leitura.Corpo == pl.Id) return leitura;
		return null;
	}

	private static string Nomes(List<Protocol.LeituraScouter> lista) =>
		string.Join(", ", lista.Select(p => $"#{p.Corpo} em {p.Pos} com {p.Bp}"));

	private void OScouterLeExato()
	{
		GD.Print("[sentidos] -- 2) O SCOUTER: toda a zona, BP efetivo e posicao precisa, sem ocupar a aba Sense");
		Vec2 c = CorredorLivre(28);
		ServerPlayer eu = StCorpo("Olho", c, 10_000);
		ServerPlayer perto = StCorpo("Perto2", Em(c, 4, 0), 8_500);
		ServerPlayer longe = StCorpo("Longe2", Em(c, 80, 0), 12_000);
		ServerPlayer outroMapa = StCorpoEm("Fora2", "Namek", 10_000);
		ServerPlayer escondido = StCorpo("Escondido2", Em(c, 2, 0), 9_000);
		escondido.Ficha.isconcealed = true;
		ServerPlayer relaxado = StCorpo("Relaxado2", Em(c, 3, 0), 9_000);
		relaxado.Ficha.relaxado = true;
		relaxado.Ficha.expressedBP = 5;
		ServerPlayer hospede = StCorpo("Hospede2", Em(c, 1, 0), 9_000);
		hospede.PossuidoPor = 99;
		ServerPlayer corpo = StCorpo("Cadaver2", Em(c, 5, 0), 9_000);
		corpo.ECadaver = true;
		ServerPlayer fraco = StCorpo("Fraco2", Em(c, 6, 0), 1);
		fraco.Ficha.expressedBP = 1;
		eu.PoderesConcedidos |= Protocol.Poder.Scouter;
		AplicarPoderes(eu);
		AfirmarSn("o aparelho sem a skill nao concede Sense", TemScouter(eu) && !TemSense(eu) && SentidosDe(eu).Count == 0);
		perto.Ficha.expressedBP = 275.5;
		var l = LeiturasSn(eu);
		AfirmarSn("o BP efetivo arredondado, e nao o base", Acha(l, perto) is { Bp: 276 } && perto.Ficha.BP != 276, Nomes(l));
		AfirmarSn("jogador a 80 tiles dentro do mapa, sem cortar nem aproximar a posicao", Acha(l, longe) is { } x && x.Pos.Equals(longe.Pos), Nomes(l));
		AfirmarSn("isconcealed sozinho com BP ainda alto continua legivel, como no antigo scouter", Acha(l, escondido) != null);
		escondido.Ficha.expressedBP = 5;
		l = LeiturasSn(eu);
		AfirmarSn("sem eu, outros mapas, corpo oculto, relaxado, hospede, cadaver ou pessoa abaixo do piso",
			Acha(l, eu) == null && Acha(l, outroMapa) == null && Acha(l, escondido) == null && Acha(l, relaxado) == null
			&& Acha(l, hospede) == null && Acha(l, corpo) == null && Acha(l, fraco) == null, Nomes(l));

		MoldeDeNpc? chefe = _moldes?.Todos.FirstOrDefault(m => m.EhChefe);
		MoldeDeNpc? comum = _moldes?.Todos.FirstOrDefault(m => !m.EhChefe && m.Tipo != TipoDeNpc.Animal);
		MoldeDeNpc? animal = _moldes?.Get("animal_galinha");
		AfirmarSn("o catalogo tem NPC comum, chefe e uma galinha de 1 BP", comum != null && chefe != null && animal != null && Animais.BpDe(animal) == 1);
		if (comum == null || chefe == null || animal == null) return;

		ServerPlayer Npc(MoldeDeNpc m, int n, double bp)
		{
			ServerPlayer p = StCorpo("MesmoNome", Em(c, 70 + n, 0), bp);
			p.Papel = new PapelDeNpc(m, (ulong)n);
			p.Conta = "";
			p.Ficha.expressedBP = bp;
			return p;
		}
		var guarda = Npc(comum, 1, 700);
		var rei = Npc(chefe, 2, 9000);
		var bicho = Npc(animal, 3, Animais.BpDe(animal));
		l = LeiturasSn(eu);
		AfirmarSn("NPC comum, chefe e animal homonimos alem dos antigos 40 tiles, inclusive galinha de 1 BP",
			Acha(l, guarda) is { Bp: 700 } && Acha(l, rei) is { Bp: 9000 } && Acha(l, bicho) is { Bp: 1 }, Nomes(l));
		bicho.Ficha.relaxado = true;
		AfirmarSn("a excecao para a fauna nao quebra o sigilo de energia", Acha(LeiturasSn(eu), bicho) == null);
	}

	private void OVisorNoFio()
	{
		Vec2 c = CorredorLivre(20);
		ServerPlayer eu = StCorpo("Lente", c, 10_000);
		ServerPlayer outro = StCorpo("Vizinho", Em(c, 2, 0), 20_000);
		outro.Pos = new Vec2(-3.25f, 123.75f);
		outro.Ficha.expressedBP = 100_000_000;
		void Pedir(bool ligado, uint geracao)
		{
			var pedido = Protocol.Begin(Protocol.C2S.VisorScouter);
			pedido.Put(ligado);
			pedido.Put(geracao);
			var dados = new NetDataReader(pedido.CopyData());
			dados.GetByte();
			ReceberVisorScouter(eu, dados);
		}
		void Equipado(bool sim)
		{
			if (sim) eu.PoderesConcedidos |= Protocol.Poder.Scouter;
			else eu.PoderesConcedidos &= ~Protocol.Poder.Scouter;
			AplicarPoderes(eu);
		}

		Pedir(true, 1);
		AfirmarSn("G sem scouter nao consegue ler", PacoteDoVisorScouter(eu) == null);
		Equipado(true);
		AfirmarSn("equipar nao liga o visor, mesmo com pedido anterior", PacoteDoVisorScouter(eu) == null);
		Pedir(true, 2);
		Pedir(false, 3);
		AfirmarSn("desligar antes do tique nao produz leitura", PacoteDoVisorScouter(eu) == null);
		Pedir(true, 4);
		var primeiro = PacoteDoVisorScouter(eu);
		AfirmarSn("primeiro quadro sai sem precisar de Sense", primeiro != null);
		if (primeiro == null) return;
		var leitor = new NetDataReader(primeiro.CopyData());
		byte opcode = leitor.GetByte();
		var (g, zona, lista) = leitor.GetVisorScouter();
		AfirmarSn("fio do visor traz geracao, mapa, id, BP ate o teto e coordenadas inclusive negativas",
			opcode == (byte)Protocol.S2C.VisorScouter && g == 4 && zona == eu.Zone.Hash && leitor.EndOfData
			&& Acha(lista, outro) is { Bp: 100_000_000 } p && p.Pos.Equals(outro.Pos), Nomes(lista));
		Pedir(true, 4);
		AfirmarSn("pedido repetido sem mudanca nao envia nada", PacoteDoVisorScouter(eu) == null);
		outro.Ficha.expressedBP++;
		var teto = new NetDataReader(PacoteDoVisorScouter(eu)!.CopyData());
		teto.GetByte();
		AfirmarSn("acima do teto chega NaN e o visor parado nao repete a lista", Acha(teto.GetVisorScouter().Lista, outro) is { } a
			&& double.IsNaN(a.Bp) && PacoteDoVisorScouter(eu) == null);
		outro.Pos += new Vec2(1, 0);
		AfirmarSn("uma mudanca so de posicao ja atualiza", PacoteDoVisorScouter(eu) != null);
		outro.Ficha.relaxado = true;
		outro.Ficha.expressedBP = 5;
		var vazio = new NetDataReader(PacoteDoVisorScouter(eu)!.CopyData());
		vazio.GetByte();
		AfirmarSn("o ultimo alvo sumiu, o visor recebe lista vazia", vazio.GetVisorScouter().Lista.Count == 0);
		ZoneList(eu.Zone.Hash).Remove(eu);
		eu.Zone = ZoneKey.Premade("Namek");
		ZoneList(eu.Zone.Hash).Add(eu);
		var viagem = new NetDataReader(PacoteDoVisorScouter(eu)!.CopyData());
		viagem.GetByte();
		var mapa = viagem.GetVisorScouter();
		AfirmarSn("viajar reenvia mesmo duas listas vazias", mapa.Zona != zona && mapa.Zona == eu.Zone.Hash && mapa.Geracao == 4 && mapa.Lista.Count == 0);
		Pedir(false, 5);
		AfirmarSn("G desliga o visor sem tirar o scouter", TemScouter(eu) && PacoteDoVisorScouter(eu) == null);
		Pedir(true, 6);
		AfirmarSn("religar reenvia mesmo a lista anterior", PacoteDoVisorScouter(eu) != null);
		Equipado(false);
		Equipado(true);
		AfirmarSn("tirar e equipar entre tiques exige novo G", eu.GeracaoVisorScouter == null && PacoteDoVisorScouter(eu) == null);
		Pedir(true, 7);
		eu.Poderes &= ~Protocol.Poder.Scouter;
		AfirmarSn("o tique confere o bit de novo antes de revelar BP", PacoteDoVisorScouter(eu) == null && eu.GeracaoVisorScouter == null);

		var muitos = new List<Protocol.LeituraScouter>();
		for (int id = 1; id <= 300; id++) muitos.Add(new(id, Em(c, id, 0), id * 1000));
		var w = Protocol.Begin(Protocol.S2C.VisorScouter);
		w.PutVisorScouter(8, zona, muitos);
		var r = new NetDataReader(w.CopyData());
		r.GetByte();
		AfirmarSn("300 corpos no mesmo mapa nao param em 255 e custam 16 bytes por corpo",
			r.GetVisorScouter().Lista.SequenceEqual(muitos) && r.EndOfData && w.Length == 17 + 16 * muitos.Count);
	}

	// =====================================================================
	// 3) O SIGILO NO FIO
	// =====================================================================
	private void OSigiloNoFio()
	{
		GD.Print("[sentidos] -- 3) O SIGILO NO FIO: o pacote aberto com o leitor do cliente");
		Vec2 c = CorredorLivre(20);
		ServerPlayer eu = StCorpo("Leitor", c, 10_000, sense: true);
		ServerPlayer outro = StCorpo("Outro", Em(c, 3, 0), 20_000);

		var lista = SentidosDe(eu);
		NetDataWriter w = PacoteDeSentidos((byte)NivelDoSense(eu), lista);
		var r = new NetDataReader(w.CopyData());
		byte opcode = r.GetByte();
		(bool scanLido, byte nivelLido, List<Protocol.PresencaState> lido) = r.GetSentidos();
		AfirmarSn("o opcode e S2C.Sentidos e o modo lido e Sense", opcode == (byte)Protocol.S2C.Sentidos && !scanLido);
		AfirmarSn("(2026-10-18) ...e o NIVEL do Sense de quem le viaja junto (a aba diz o alcance)", nivelLido == NivelDoSense(eu), $"{nivelLido}");
		AfirmarSn("o pacote acabou exatamente onde o leitor parou (nenhum byte sobrando ou faltando)", r.EndOfData, $"{r.AvailableBytes} sobrando");
		AfirmarSn("o que foi lido e o que foi escrito (mesma contagem; nome, assinatura, alcance, %, distancia, rumo iguais)",
				  lido.Count == lista.Count && lido.Count > 0 && lido.Zip(lista).All(par => Igual(par.First, par.Second)));
		AfirmarSn("SIGILO: no pacote de Sense NENHUM BP absoluto viaja -- todo `Bp` lido e NaN", lido.All(p => double.IsNaN(p.Bp)));
		Protocol.PresencaState? po = Acha(lido, outro);
		float esperado = (float)Math.Round(outro.Ficha.expressedBP / Math.Max(eu.Ficha.expressedBP, 1) * 100, MidpointRounding.AwayFromZero);
		AfirmarSn($"...o que viaja e a razao ({esperado}%), que nao e o numero do Outro ({outro.Ficha.expressedBP:0})",
				  po is { } p && Math.Abs(p.PoderRelativo - esperado) < 1e-6 && Math.Abs(p.PoderRelativo - outro.Ficha.expressedBP) > 1,
				  $"{po?.PoderRelativo}");

		// o mesmo leitor, no universo (o nivel 5): continua sem numero
		eu.Niveis.Por(Jandirus.Core.Skills.SenseEmNiveis.Path, Jandirus.Core.Skills.SenseEmNiveis.Universo);
		lista = SentidosDe(eu);
		r = new NetDataReader(PacoteDeSentidos((byte)NivelDoSense(eu), lista).CopyData());
		r.GetByte();
		(_, _, lido) = r.GetSentidos();
		AfirmarSn("...mesmo no universo (nivel 5), sem scouter: nada de numero absoluto no fio", lido.Count > 0 && lido.All(p => double.IsNaN(p.Bp)) && r.EndOfData);

		// O tique envia a mesma aba com o scouter equipado. O visor tem um opcode proprio.
		eu.PoderesConcedidos |= Protocol.Poder.Scouter;
		AplicarPoderes(eu);
		EscutaDeSentidos = [];
		TickDosSentidos();
		NetDataWriter? comScouter = EscutaDeSentidos.FirstOrDefault(e => e.Quem == eu.Id).Pacote;
		EscutaDeSentidos = null;
		AfirmarSn("o Sense continua saindo com o scouter equipado", comScouter != null);
		if (comScouter == null) return;
		r = new NetDataReader(comScouter.CopyData());
		opcode = r.GetByte();
		(scanLido, nivelLido, lido) = r.GetSentidos();
		AfirmarSn("Sense equipado mantem nivel, alcance e sigilo, sem Scan",
			opcode == (byte)Protocol.S2C.Sentidos && !scanLido && nivelLido == NivelDoSense(eu) && Acha(lido, outro) != null
			&& lido.All(p => double.IsNaN(p.Bp)) && r.EndOfData, Nomes(lido));
	}

	private static bool Igual(Protocol.PresencaState a, Protocol.PresencaState b) =>
		a.Nome == b.Nome && a.Assinatura == b.Assinatura && a.Alcance == b.Alcance
		&& (a.PoderRelativo.Equals(b.PoderRelativo)) && a.Bp.Equals(b.Bp)
		&& a.Distancia == b.Distancia && a.Rumo == b.Rumo && a.X == b.X && a.Y == b.Y && a.Zona == b.Zona && a.Chefe == b.Chefe
		&& a.Corpo == b.Corpo;

	// =====================================================================
	// 4) O REENVIO
	// =====================================================================
	private void OReenvioSoNaMudanca()
	{
		GD.Print("[sentidos] -- 4) O REENVIO: a 1 Hz, so pra quem sente, e so quando a lista muda");
		Vec2 c = CorredorLivre(20);
		ServerPlayer eu = StCorpo("Atento", c, 10_000, sense: true);
		ServerPlayer cego = StCorpo("Distraido", Em(c, 1, 0), 10_000);
		ServerPlayer alvo = StCorpo("Andarilho", Em(c, 4, 0), 9_000);

		EscutaDeSentidos = [];
		int Quantos(ServerPlayer p) => EscutaDeSentidos!.Count(e => e.Quem == p.Id);
		int UltimaContagem(ServerPlayer p)
		{
			NetDataWriter? w = EscutaDeSentidos!.LastOrDefault(e => e.Quem == p.Id).Pacote;
			if (w == null) return -1;
			var r = new NetDataReader(w.CopyData());
			r.GetByte();
			return r.GetSentidos().Lista.Count;
		}

		TickDosSentidos();
		// O DISTRAIDO TAMBEM E SENTIDO (esta a 1 tile e tem energia): a lista do Atento tem DOIS. E ele
		// que fica quando o Andarilho some -- a prova de que "esvaziar" nao e a unica mudanca que reenvia.
		AfirmarSn("o primeiro tique manda UM pacote a quem tem Sense, com os dois vizinhos dentro (o Distraido tambem e sentido)",
				  Quantos(eu) == 1 && UltimaContagem(eu) == 2, $"{Quantos(eu)} pacotes, {UltimaContagem(eu)} presencas");
		AfirmarSn("...e NENHUM a quem nao tem Sense nem scouter", Quantos(cego) == 0, $"{Quantos(cego)}");
		TickDosSentidos();
		TickDosSentidos();
		AfirmarSn("dois tiques sem nada mudar: nenhum pacote novo (a assinatura segura)", Quantos(eu) == 1, $"{Quantos(eu)}");

		alvo.Pos = Em(alvo.Pos, 1, 0);
		TickDosSentidos();
		AfirmarSn("o Andarilho anda um tile: a distancia muda e o pacote sai de novo (2)", Quantos(eu) == 2, $"{Quantos(eu)}");
		TickDosSentidos();
		AfirmarSn("...e parado de novo, nada (continua 2)", Quantos(eu) == 2, $"{Quantos(eu)}");

		alvo.Ficha.isconcealed = true;
		TickDosSentidos();
		AfirmarSn("o Andarilho se esconde: ele sai da lista (sobra o Distraido) e o pacote sai de novo (3) -- sumir tambem e mudanca",
				  Quantos(eu) == 3 && UltimaContagem(eu) == 1, $"{Quantos(eu)} pacotes, {UltimaContagem(eu)} presencas");

		eu.Livro.Esquecer(StSense);
		AplicarPoderes(eu);
		TickDosSentidos();
		AfirmarSn("sem a skill o tique nao manda nada (continua 3)", Quantos(eu) == 3 && !TemSense(eu), $"{Quantos(eu)}");

		eu.Livro.Dar(StSense);
		AplicarPoderes(eu);
		TickDosSentidos();
		AfirmarSn("de volta com a skill, a lista sai de novo (4) MESMO igual a de antes (so o Distraido): perder o sentido apaga a assinatura",
				  Quantos(eu) == 4 && UltimaContagem(eu) == 1, $"{Quantos(eu)} pacotes, {UltimaContagem(eu)} presencas");

		alvo.Ficha.isconcealed = false;
		TickDosSentidos();
		AfirmarSn("...e o Andarilho reaparecendo e mais um (5), com os dois dentro de novo",
				  Quantos(eu) == 5 && UltimaContagem(eu) == 2, $"{Quantos(eu)} pacotes, {UltimaContagem(eu)} presencas");
		EscutaDeSentidos = null;
	}
}
