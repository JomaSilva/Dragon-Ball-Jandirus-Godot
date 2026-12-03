using Jandirus.Core.Forms;
using Jandirus.Core.Races;
using Jandirus.Core.Skills;
using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Core.Npc;

/// <summary>O que o sorteio devolve: os MESMOS quatro objetos que um jogador tem, mais o papel.</summary>
public readonly record struct FichaSorteada(
	Fighter Ficha, SkillBook Livro, NiveisDeSkill Niveis, PapelDeNpc Papel,
	string Nome, string Genero, string Raca, string Classe);

/// <summary>
/// O SORTEIO DA FICHA DE UM NPC -- de uma semente e um molde sai um lutador completo.
///
/// ============================ A COERENCIA E CONSEQUENCIA, NAO CONFERENCIA ============================
/// O jeito errado de fazer isto e sortear cada coisa por conta: um BP, umas skills de uma lista, umas
/// formas de outra. Sai o boneco que o dono descreveu -- *"um NPC com BP de SSJ3 e sem nenhuma skill
/// de Ki"* -- e sai tambem o oposto, um bicho de 2 mil de BP sabendo Kaio-ken, porque nada liga um
/// sorteio ao outro.
///
/// Aqui os quatro sorteios sao um FUNIL, e cada elo passa pela porta de producao:
///
///   raca/classe  ->  `Birth.Nascer`         a porta unica de nascimento (Birth.cs:64)
///   BP           ->  a faixa do molde, ou a media do servidor (o `NPCTicker`, NPClist.dm:72)
///   marcos       ->  uma funcao do BP -- e o unico numero inventado aqui, e ele e dado (`npcs.json`)
///   skills       ->  `SkillBook.Aprender`   com gate de raca, de ARVORE, pre-requisito e custo
///   niveis       ->  `NiveisDeSkill.Por`    o degrau que abre capacidade (voar pede 50)
///   formas       ->  `EstadoDeForma.Proxima` o MESMO seletor da tecla C
///
/// Ou seja: **um NPC nunca sabe o que um jogador daquela raca com aquele orcamento nao poderia
/// saber, e nunca tem uma forma que aquele BP nao abriria.** Nao ha nenhuma checagem de coerencia
/// escrita -- a coerencia e o que sobra depois de passar pelos mesmos funis.
/// ================================================================================================
///
/// ============================ NADA AQUI LE UM `Random` GLOBAL ============================
/// A semente e ARGUMENTO, e cada sorteio tem gerador proprio derivado de (semente + nome do campo).
/// E o mesmo desenho do <see cref="LimiaresPessoais"/>, pelas mesmas duas razoes que ja custaram
/// caro naquele arquivo: um `Random` compartilhado faz o resultado depender da ORDEM das chamadas
/// (acrescentar um sorteio novo no meio mudaria todos os seguintes) e `GetHashCode()` de string e
/// randomizado por processo (o mesmo NPC daria numeros diferentes a cada reinicio).
///
/// Consequencia direta, e e a resposta a pergunta do determinismo: **dois servidores com a mesma
/// semente produzem o mesmo NPC** -- mesma raca, mesma classe, mesmo BP, mesmas skills, mesmas
/// formas. A UNICA excecao e o molde que pede <see cref="MoldeDeNpc.BpRelativo"/>, que le a media
/// do servidor de proposito (e a dificuldade seguindo os jogadores, como no original).
/// ====================================================================================
/// </summary>
public static class SorteioDeNpc
{
	/// <summary>
	/// A SEMENTE DE UM NPC. Tres coisas: o universo, a receita e o LUGAR onde ele nasce.
	///
	/// Com as tres, o segundo saibaman do ponto de spawn 4 de Vegeta e sempre o mesmo saibaman --
	/// em qualquer maquina, em qualquer reinicio. Sem a terceira, todos os saibamen do servidor
	/// seriam clones.
	/// </summary>
	public static ulong SementeDe(ulong seedDoUniverso, string moldeId, ulong lugar) =>
		Espaco.Misturar(seedDoUniverso, Espaco.Hash64(moldeId), lugar);

	/// <summary>
	/// AS RACAS QUE ESTE MOLDE PODE TER NESTE PLANETA: a lista dele, ou o berco do planeta, ou (o vilao avulso) o forasteiro. Vazia = ali
	/// nao nasce ninguem dele, e o <see cref="Sortear"/> recusa. (2026-10-27) Funcao propria porque ganhou um segundo leitor: a lista da
	/// mente so guarda o habitante visto num lugar onde ele PODE nascer (`GameServer.AnotarHabitantesVistos`) -- e a pergunta tem que ser
	/// esta, e nao uma copia dela.
	/// </summary>
	public static string[] RacasPossiveis(MoldeDeNpc molde, string planeta, RaceCatalog racas)
	{
		string[] pool = molde.Racas.Length > 0
			? molde.Racas
			: Bercos.RacasNascidasEm(planeta, racas.Protos.Keys);

		// (2026-10-23) O VILAO AVULSO NUM MUNDO GERADO: ninguem tem berco la, e ele e um FORASTEIRO -- a raca sai da lista do
		// `VilaoAvulso.RacasDoForasteiro` (o porque esta la). So o vilao: o HABITANTE sem berco continua gritando no `Sortear`.
		if (pool.Length == 0 && molde.Tipo == TipoDeNpc.Vilao && !VilaoAvulso.ForasteiroSemRacaDeTeste)
			pool = [.. VilaoAvulso.RacasDoForasteiro.Where(racas.Protos.ContainsKey)];
		return pool;
	}

	/// <summary>
	/// MONTA A FICHA. `mediaDoServidor` so e lido por molde com <see cref="MoldeDeNpc.BpRelativo"/>. (2026-10-23) Quem chama escolhe
	/// QUAL media: o servidor passa a do servidor inteiro, e o vilao avulso a do planeta onde ele nasce (`GameServer.NascerVilao`).
	///
	/// `skills` pode ser nulo (servidor sem `skills.json`): o NPC nasce sem livro, como um jogador
	/// nasceria -- e o aviso ja e dado no carregamento, nao aqui.
	/// </summary>
	public static FichaSorteada Sortear(MoldeDeNpc molde, ulong semente, RaceCatalog racas,
										SkillCatalog? skills, string planeta, double mediaDoServidor)
	{
		// --- 1. QUEM ELE E -------------------------------------------------
		// ============================ A POOL VAZIA SAI DO BERCO, E NAO DO MENU ============================
		// Pool vazia = **as racas cujo BERCO e este planeta** -- a `PlanetaNatal` lida ao contrario,
		// que e a MESMA regra que decide onde o jogador nasce.
		//
		// Isto era `CharacterDraft.RacasDoPlaneta(planeta)`, a tabela do MENU DE CRIACAO, e a troca
		// conserta um defeito de verdade: aquela tabela **nao e** a inversa do berco (ela poe Icer em
		// Vegeta e Arlian/Makyo em Namek, divergencias que o cabecalho da `PlanetaNatal` documenta),
		// entao um cidadao de Vegeta podia nascer Frost Demon -- pela regra do menu -- enquanto o
		// jogador Frost Demon nasce em Icer pela regra do berco. Duas respostas pra "onde esta raca
		// mora", e o NPC usando a errada.
		//
		// Ela tambem devolvia `[]` pra qualquer planeta fora dos cinco do menu, e o `Escolher` caia no
		// padrao "Human": um cidadao de Icer nasceria humano por acidente, calado.
		// ============================================================================================
		string[] pool = RacasPossiveis(molde, planeta, racas);

		// SEM NINGUEM PRA NASCER ALI, NAO SE INVENTA NINGUEM. `Escolher` cairia no "Human" e o
		// planeta ganharia habitantes humanos sem que nada no dado dissesse isso -- a armadilha 5 da
		// PARTE 3 ("silencio no lugar de erro") na forma mais cara: dado errado virando jogo plausivel.
		if (pool.Length == 0)
			throw new InvalidOperationException(
				$"molde '{molde.Id}': nenhuma raca tem berco em '{planeta}' e o molde nao declara "
				+ "'racas'. Ou o planeta esta errado no povoamento, ou o molde precisa da lista.");

		string raca = Escolher(pool, semente, "raca", "Human");
		string genero = Escolher(molde.Generos, semente, "genero", "Male");

		// A CLASSE CRAVADA PODE SER UMA LINHAGEM, e as duas entram por portas diferentes do
		// `Birth`: linhagem e escolha do jogador (e o `Birth.RollClass` a converte em classe),
		// classe e resultado. Distinguir pela propria tabela da criacao evita um campo "ehLinhagem"
		// no molde que alguem preencheria errado.
		bool ehLinhagem = Array.Exists(CharacterDraft.EscolhasDeClasse(raca),
			c => string.Equals(c, molde.Classe, StringComparison.OrdinalIgnoreCase));
		string linhagem = ehLinhagem ? molde.Classe : "";
		string classeForcada = !ehLinhagem ? molde.Classe : "";

		// A POOL DA RACA VEM PRIMEIRO -- e o `npc_random_name(race)`. Ver `MoldeDeNpc.NomesPorRaca`
		// pro motivo de o cidadao precisar disto e o inimigo nao.
		string[] poolDeNomes = molde.NomesPorRaca.TryGetValue(raca, out string[]? pr) && pr.Length > 0
			? pr : molde.Nomes;

		string nome = poolDeNomes.Length > 0
			? Escolher(poolDeNomes, semente, "nome", molde.Nome)
			: molde.Nome.Length > 0 ? molde.Nome : raca;

		Fighter f = Birth.Nascer(racas, raca, linhagem, Sorteador(semente, "classe"), nome,
								 classeForcada: classeForcada);

		// (v0.3.0) O SANGUE DO BIO-ANDROIDE DO MOLDE: as racas doadoras dele, e o folego no vacuo de quem respira entre elas --
		// o que o parto do laboratorio grava (`GameServer.NascerBioAndroide`), aqui gravado pelo molde.
		if (molde.SangueDoBio.Length > 0)
		{
			f.bio_racas_dna = [.. molde.SangueDoBio];
			f.bio_dna_respira = molde.SangueDoBio.Any(r => Vacuo.RespiraNoVacuo(r));
			// (2026-10-17) AS SEIS SKILLS DO DNA do bio NPC: ele escolhe sozinho, ao nascer -- o rodizio das racas do sangue, as ativas primeiro
			// (`Races.SkillsRaciais.EscolhaDoNpc`). O adendo do dono da a escolha ao bio; o Cell nao tem quem aperte os botoes.
			f.bio_skills = (uint)Races.SkillsRaciais.EscolhaDoNpc(f.bio_racas_dna);
		}

		// --- 2. A IDADE, NO PLATO EM QUE ELA NAO COBRA NADA -----------------
		// `DivisorDeIdade` vale exatamente 1 entre a idade adulta e o auge da raca
		// (Envelhecimento.cs:130-140). Sortear DENTRO desse plato da variedade de ficha sem mexer
		// no poder -- o BP do molde e o BP que o jogador vai sentir.
		//
		// Fora dele o NPC bateria com ate 3/4 do que a ficha promete, e o dono leria isso como
		// "o Freeza de 530 mil bate como 400 mil" sem nada na tela explicando.
		//
		// (2026-12-02, o pedido 281) A RACA DE AUGE MENOR QUE OS 25 (o Saibaman: auge 10, lifespan 15): os 25 de antes o poem dez anos alem
		// da vida, a 40% do poder (o peso do lifespan; 36% ate 2026-12-03, o pedido 282, com a curva antiga). Ele nasce no auge (`Envelhecimento.NoMaximoOAuge`), onde a
		// curva vale 1 pra raca que chega ao auge antes dos 25 (`DivisorDeIdade`) -- o mesmo 1 que os 25 lhe davam.
		double auge = Envelhecimento.AugeDaRaca(raca);
		f.Idade = auge <= Envelhecimento.IdadeAdulta
			? Envelhecimento.NoMaximoOAuge(raca, Envelhecimento.IdadeAdulta)
			: Sorteador(semente, "idade").Next((int)Envelhecimento.IdadeAdulta, (int)auge + 1);

		// --- 3. O PODER ----------------------------------------------------
		f.BP = SortearBp(molde, semente, mediaDoServidor);

		// --- 4. O QUE ELE APRENDEU -----------------------------------------
		var livro = new SkillBook();
		var niveis = new NiveisDeSkill();
		if (skills != null)
		{
			livro.Conceder(MarcosDe(molde, f.BP));
			GastarOsMarcos(livro, skills, f, raca, f.Class, semente, molde.Vocacao);

			// ENSINADAS, NAO COMPRADAS. `Dar` nao passa por gate nenhum de proposito -- e o caminho
			// do Kaio-ken e da Genkidama, que sao skills SOLTAS (nao pendem de arvore: ver
			// SkillBook.cs:134) e por isso nunca poderiam ser compradas por ninguem.
			foreach (string p in molde.Dadas) livro.Dar(p);

			// OS TALENTOS DESTE CORPO, sorteados da pool do molde pela semente dele (dono, 2026-10-12): e o que faz
			// dois viloes do mesmo molde nao lutarem igual. Ensinados, como as dadas. Ver `SortearTalentos`.
			List<(string Path, int Nivel)> talentos = SortearTalentos(molde, semente, skills);
			foreach ((string p, _) in talentos) livro.Dar(p);

			EfeitosDeSkill.Aplicar(f, skills, livro.Aprendidas);

			// O DEGRAU EM QUE AS SKILLS NASCEM. Nao e enfeite: `Ki_Unlocked` no nivel 50 e a porta
			// do voo (GameServer.Voo.cs:118). Um NPC com a skill no nivel 1 tem a skill e nao sai
			// do chao -- e o jogador leria isso como uma IA que "nao sabe voar".
			if (molde.NivelDasSkills > 0)
				foreach (string p in livro.Aprendidas) niveis.Por(p, (int)molde.NivelDasSkills);
			foreach ((string p, double n) in molde.Niveis) niveis.Por(p, (int)n);
			// O TALENTO QUE PEDE UM DEGRAU nasce nele -- ou no nivel geral do molde, se este for maior.
			foreach ((string p, int n) in talentos)
				if (n > 0) niveis.Por(p, Math.Max(n, (int)molde.NivelDasSkills));
			niveis.Aplicar(f);

			// (2026-10-30, o pedido 176) o Bills leva a vocacao inteira, no nivel -- ver `ComprarTodaAVocacao`
			if (molde.TodasDaVocacao) ComprarTodaAVocacao(livro, niveis, skills, f, raca, f.Class, molde);
		}

		// --- 5. FECHAR A FICHA ---------------------------------------------
		Normalizar(f);

		var papel = new PapelDeNpc(molde, semente);
		return new FichaSorteada(f, livro, niveis, papel, nome, genero, raca, f.Class);
	}

	// =====================================================================
	// OS TALENTOS
	// =====================================================================
	/// <summary>
	/// DEFEITO INJETADO (bancada `--v020teste`): nenhum corpo sorteia talento -- o povoamento de antes de 2026-10-12,
	/// em que todo NPC do mesmo molde nascia com o mesmo kit. Lido pela propria <see cref="SortearTalentos"/>.
	/// </summary>
	public static bool TalentosDesligadosDeTeste;

	/// <summary>
	/// OS TALENTOS DE UM CORPO: <see cref="MoldeDeNpc.QuantosTalentos"/> entradas da pool do molde, sem repetir,
	/// tiradas por um gerador proprio da semente (`Sorteador(semente, "talentos")`) -- o mesmo corpo nasce com os
	/// mesmos talentos em qualquer reinicio, e o talento nao anda junto com o cabelo nem com o nome.
	///
	/// A entrada que nao existe no catalogo de skills e pulada (e nao gasta a vez): um typepath digitado errado no
	/// `npcs.json` nao pode virar uma skill fantasma no livro de ninguem.
	/// </summary>
	public static List<(string Path, int Nivel)> SortearTalentos(MoldeDeNpc molde, ulong semente, SkillCatalog? skills)
	{
		var saida = new List<(string, int)>();
		if (TalentosDesligadosDeTeste || molde.QuantosTalentos <= 0) return saida;

		var pool = new List<(string Path, int Nivel)>();
		foreach (string bruto in molde.Talentos)
		{
			(string path, int nivel) = LerTalento(bruto);
			if (path.Length > 0 && (skills == null || skills.Get(path) != null)) pool.Add((path, nivel));
		}

		Random r = Sorteador(semente, "talentos");
		int quantos = (int)Math.Floor(molde.QuantosTalentos);
		if (r.NextDouble() < molde.QuantosTalentos - quantos) quantos++;

		for (int i = 0; i < quantos && pool.Count > 0; i++)
		{
			int k = r.Next(pool.Count);
			saida.Add(pool[k]);
			pool.RemoveAt(k);
		}
		return saida;
	}

	/// <summary>`/datum/skill/x@30` -> o typepath e o degrau pedido (0 = sem degrau proprio).</summary>
	public static (string Path, int Nivel) LerTalento(string bruto)
	{
		int arroba = bruto.LastIndexOf('@');
		if (arroba < 0) return (bruto.Trim(), 0);
		return (bruto[..arroba].Trim(), int.TryParse(bruto[(arroba + 1)..], out int n) ? Math.Max(n, 0) : 0);
	}

	// =====================================================================
	// O PODER
	// =====================================================================
	private static double SortearBp(MoldeDeNpc molde, ulong semente, double mediaDoServidor)
	{
		// O CHEFE NAO SORTEIA: o BP dele e o primeiro degrau da ficha pronta. E a diferenca que o
		// comentario do `BossEvents.dm:181` resume -- *"BP anunciado = BP real"*.
		if (molde.Estagios.Length > 0) return molde.Estagios[0].Bp;

		Random r = Sorteador(semente, "bp");

		if (molde.BpRelativo > 0)
		{
			// O `NPCTicker` base (NPClist.dm:72) escala o bicho pra media do servidor. A variacao de
			// +-15% e o `rand()` daquele proc: sem ela, vinte inimigos spawnados no mesmo minuto
			// teriam o MESMO BP ate o ultimo digito, e isso se ve.
			double bp = mediaDoServidor * molde.BpRelativo * (0.85 + r.Next(0, 301) / 1000.0);
			return Math.Max(bp, molde.BpPiso);
		}

		double lo = Math.Max(molde.BpMin, 1);
		double hi = Math.Max(molde.BpMax, lo);
		// `rand(lo,hi)` do DM e LINEAR (`rand(2000,5000)`, PlanetPopulation.dm:363). Uma faixa
		// log-uniforme daria uma distribuicao mais bonita e outro jogo: a maioria dos bichos cairia
		// no fundo da faixa.
		return lo + (hi - lo) * r.NextDouble();
	}

	/// <summary>
	/// O ORCAMENTO DE MARCOS. Base + um tanto por POTENCIA DE DEZ de BP.
	///
	/// E o unico numero deste arquivo que nao vem de uma funcao de producao, e por isso ele mora no
	/// `npcs.json` e nao aqui -- o dono afina a pericia dos inimigos sem recompilar. Ver
	/// <see cref="MoldeDeNpc.MarcosPorDecada"/> pro que acontece quando o jogador tambem ganhar
	/// marcos por progresso.
	/// </summary>
	public static int MarcosDe(MoldeDeNpc molde, double bp) =>
		Math.Max(0, molde.MarcosBase + (int)(molde.MarcosPorDecada * Math.Log10(Math.Max(bp, 1))));

	// =====================================================================
	// AS SKILLS -- gastar o orcamento pelas portas do jogador
	// =====================================================================
	/// <summary>
	/// COMPRA ATE NAO DAR MAIS. Cada compra e um <see cref="SkillBook.Aprender"/> -- a MESMA
	/// funcao que o botao da aba de aprendizado chama, com os mesmos seis motivos de recusa.
	///
	/// ============================ POR QUE EM VOLTAS, E NAO NUMA LISTA SO ============================
	/// Porque comprar MUDA o que da pra comprar. Metade da progressao fisica do jogo esta atras de
	/// arvores que so abrem quando os contadores `bodyskill`/`bodyreadiness` sobem
	/// (SkillBook.cs:114-123, o `growbranches()` do original), e esses contadores sao efeito das
	/// skills ja compradas. Uma lista montada de uma vez so nunca alcancaria Martial Skill nem
	/// Cultivation -- e ninguem notaria, porque o NPC nasceria com skills, so que sempre as mesmas.
	/// =========================================================================================
	/// </summary>
	private static void GastarOsMarcos(SkillBook livro, SkillCatalog cat, Fighter f,
									   string raca, string classe, ulong semente, string[] vocacao)
	{
		for (int volta = 0; volta < 200 && livro.MarcosLivres > 0; volta++)
		{
			// materializa: `Aprender` mexe no conjunto que `Ofertas` esta percorrendo
			List<Skill> podem = [.. livro.Ofertas(cat, raca, classe, vilao: false)
				.Where(o => o.Estado == Recusa.Pode && SkillCatalog.CustoDe(o.Skill) <= livro.MarcosLivres)
				.Select(o => o.Skill)];

			if (podem.Count == 0) break;

			// A ORDEM E A VOCACAO, depois o tier (o tronco antes do galho), depois um desempate
			// DETERMINISTICO por (semente, path) -- que e o que faz dois saibamen do mesmo molde
			// terem kits parecidos e nao identicos.
			Skill escolhida = podem
				.OrderBy(s => IndiceDaVocacao(cat, s.Path, vocacao))
				.ThenBy(s => s.Tier)
				.ThenBy(s => Espaco.Misturar(semente, Espaco.Hash64(s.Path), 0x5343_4B4C_5F4E_5043UL))
				.First();

			if (livro.Aprender(cat, escolhida.Path, raca, classe, vilao: false) != Recusa.Pode) break;

			// os contadores de arvore sao efeito de skill: sem reaplicar, a arvore nova so
			// apareceria na volta seguinte a proxima compra. O recalculo le a ficha AO VIVO
			// (`ContextoDeRegra.De`), entao o tier de vitrine e as portas por contador
			// (`bodyskill > 2` etc.) valem ja nesta volta -- as MESMAS regras do jogador.
			EfeitosDeSkill.Aplicar(f, cat, livro.Aprendidas);
			livro.Recalcular(cat, ContextoDeRegra.De(f, raca, classe), raca, classe);
		}
	}

	/// <summary>
	/// (2026-10-30, o pedido 176) TODA A VOCACAO, NO NIVEL -- o Bills, o dono: *"por ser um dos chefes mais fortes skills no maximo"*. Depois do
	/// sorteio de sempre, compra CADA skill das arvores da vocacao -- as dele e as sub-arvores que elas abrem (<see cref="GalhosDaVocacao"/>: a
	/// Mind abre a Effusive Mastery e a Ki Buff Mastery) -- que a ficha puder aprender, pelas MESMAS portas do jogador (raca, classe, tier, as
	/// regras que acendem cada galho, recalculadas a cada compra), pagando com marcos concedidos no custo exato.
	///
	/// AS PORTAS PEDEM PERICIA E NIVEL: a sub-arvore abre com `kieffusionskill >= 1`, a Basic Ki Efficiency acende com `kiefficiencyskill >= 5`,
	/// e o nivel de uma skill sobe pericia e tier (os degraus do `niveis.json`). Por isso as pericias de luta vao pro maximo ANTES (o mesmo
	/// `PericiasNoMaximo` que o servidor reaplica a cada segundo, `GameServer.DarODobroAoChefe`), e a compra roda em rodadas: compra o que abriu,
	/// poe no `nivelDasSkills`, aplica os degraus e tenta de novo, ate nada mais abrir.
	///
	/// Fora da vocacao nada muda: sao "as skills dele", e nao o livro inteiro do jogo. Com a Basic Ki Effusion no 100 vem a armadura de ki (20)
	/// que o Bills nao tinha.
	///
	/// E NENHUMA TECNICA NOVA PRO CEREBRO: a skill (ou a concessao de degrau) que traria uma tecnica que a IA usa -- de longe (`TecnicasDeLonge`)
	/// ou de perto (`TecnicasDeLuta`) -- e que ele ainda nao sabe fica de fora. A r1 do ag/billsforte deu a ele as sub-arvores inteiras (Masenko,
	/// Death Ball, Kienzan e mais treze de longe) e o cerebro largou o kit do Deus da Destruicao (a Fury e a Destroyer Sphere), o jeito de lutar
	/// que o dono pediu; a r2, so sem as de longe, ainda dava trinta e sete de perto (Wolf Fang Fist, Zanzoken Rush, Hold, Ki Blade...), e a luta
	/// dele passou a andar pelo mapa -- o Whis nao achava mais de onde assistir. As maestrias e as passivas entram; tecnica nova, nao (a Basic Ki
	/// Efficiency, que traria o buff Efficiency, fica de fora com a armadura dela).
	/// </summary>
	private static void ComprarTodaAVocacao(SkillBook livro, NiveisDeSkill niveis, SkillCatalog cat, Fighter f, string raca, string classe,
											MoldeDeNpc molde)
	{
		HashSet<string> galhos = GalhosDaVocacao(cat, molde.Vocacao);
		var sabidos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (string p in livro.Aprendidas)
			if (cat.Get(p) is { } s)
				foreach (string v in TecnicasDoCerebroDe(s)) sabidos.Add(v);
		bool SemTecnicaNova(Skill s) => TecnicasDoCerebroDe(s).All(sabidos.Contains);
		f.PericiasNoMaximo(PericiaDoChefe, []);
		for (int rodada = 0; rodada < 20; rodada++)
		{
			var novas = new List<string>();
			// O MESMO CONTEXTO DO SERVIDOR (`GameServer.Skills`): a ficha ao vivo, e o galho que um degrau de nivel acende
			ContextoDeRegra ctx = ContextoDeRegra.De(f, raca, classe);
			ctx.DestravadasPorDegrau = () => niveis.Destravadas();
			for (int volta = 0; volta < 400; volta++)
			{
				livro.Recalcular(cat, ctx, raca, classe);
				// `SemMarcos` tambem: o orcamento do sorteio ja foi gasto, e o que falta e concedido logo abaixo, no custo exato
				Skill? proxima = livro.Ofertas(cat, raca, classe, vilao: false)
					.Where(o => o.Estado is Recusa.Pode or Recusa.SemMarcos && galhos.Contains(o.Skill.Path) && SemTecnicaNova(o.Skill))
					.Select(o => o.Skill)
					.OrderBy(s => s.Tier)
					.ThenBy(s => s.Path, StringComparer.Ordinal)
					.FirstOrDefault();
				if (proxima == null) break;

				livro.Conceder(SkillCatalog.CustoDe(proxima));
				if (livro.Aprender(cat, proxima.Path, raca, classe, vilao: false) != Recusa.Pode) break;
				novas.Add(proxima.Path);
				EfeitosDeSkill.Aplicar(f, cat, livro.Aprendidas);
			}
			// O QUE UM DEGRAU DE NIVEL CONCEDE (o `ConcederPorDegrau` do servidor), ja no nivel do molde
			foreach ((string p, int n) in niveis.ConcessoesPendentes(livro).ToList())
			{
				if (cat.Get(p) is not { Arvore: false } dada || !SemTecnicaNova(dada)) continue;
				livro.Dar(p);
				niveis.Por(p, Math.Max(n, (int)molde.NivelDasSkills));
				novas.Add(p);
			}
			if (novas.Count == 0) break;
			if (molde.NivelDasSkills > 0)
				foreach (string p in novas) niveis.Por(p, Math.Max(niveis.Nivel(p), (int)molde.NivelDasSkills));
			niveis.Aplicar(f);
			EfeitosDeSkill.Aplicar(f, cat, livro.Aprendidas);
		}
	}

	/// <summary>A pericia de luta do chefe: o teto da escala do DM -- a mesma do servidor (`GameServer.PericiaDoChefe`).</summary>
	private const double PericiaDoChefe = 100;

	/// <summary>
	/// (2026-10-30, o pedido 176) AS TECNICAS QUE O CEREBRO USARIA E QUE ESTA SKILL TRAZ: os verbos dela e os dos degraus de nivel dela
	/// (`niveis.json`) que estao no arsenal da IA -- de longe (`TecnicasDeLonge`) ou de perto (o `Gate` de uma linha da `TecnicasDeLuta`).
	/// </summary>
	private static IEnumerable<string> TecnicasDoCerebroDe(Skill s)
	{
		foreach (string v in s.Verbos)
			if (EhDoCerebro(v)) yield return v;
		if (RegrasDeNivel.Get(s.Path) is not { } regra) yield break;
		foreach (Jandirus.Core.Skills.Degrau d in regra.Degraus)
			foreach (string v in d.Verbos)
				if (EhDoCerebro(v)) yield return v;
	}

	private static bool EhDoCerebro(string verbo) => TecnicasDeLonge.Get(verbo) != null || GatesDeLuta.Contains(verbo);

	private static HashSet<string>? _gatesDeLuta;

	/// <summary>Os verbos que destravam uma tecnica de perto da IA (o `Gate` de cada linha da `TecnicasDeLuta`). Montado na primeira pergunta.</summary>
	private static HashSet<string> GatesDeLuta =>
		_gatesDeLuta ??= new HashSet<string>(TecnicasDeLuta.Todas.ToArray().Select(l => l.Gate), StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// (2026-10-30, o pedido 176) OS GALHOS DAS ARVORES DA VOCACAO: os das arvores dela e os das que as regras `arvore;` delas abrem (a Mind
	/// abre a Effusive Mastery e a Ki Buff Mastery), recursivamente.
	/// </summary>
	private static HashSet<string> GalhosDaVocacao(SkillCatalog cat, string[] vocacao)
	{
		var galhos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var vistas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var fila = new Queue<string>(vocacao);
		while (fila.Count > 0)
		{
			string p = fila.Dequeue();
			if (!vistas.Add(p) || cat.Get(p) is not { Arvore: true } arvore) continue;
			foreach (string g in arvore.Galhos) galhos.Add(g);
			foreach (RegraDeArvore r in arvore.RegrasDeGalho)
				if (r.Tipo == TipoDeRegra.AbreArvore) fila.Enqueue(r.Alvo);
		}
		return galhos;
	}

	/// <summary>
	/// Em que posicao da vocacao esta skill cai. Fora dela = por ultimo.
	///
	/// ============================ A VOCACAO E POR ARVORE, E NAO SO POR PREFIXO ============================
	/// A primeira versao daqui casava por prefixo de typepath e nao selecionava NADA -- e a bancada
	/// pegou pelo efeito, nao pela leitura: nenhum NPC destravava arvore por progresso.
	///
	/// O motivo e que as skills de corpo do jogo nao moram sob um prefixo comum: `blocking`,
	/// `training`, `grace` e `bulk` estao TODAS soltas em `/datum/skill/<nome>`. O que as junta e a
	/// ARVORE que as pendura (`/datum/skill/tree/Body`), que e o mesmo gate que o `SkillBook` ja usa
	/// pra decidir quem pode comprar o que. Escrever a vocacao com o vocabulario do proprio jogo era
	/// a saida; casar por texto era a ilusao dela.
	///
	/// O prefixo continua valendo pra quem quer apontar uma skill (ou um ramo) exato --
	/// `/datum/skill/mind/Ki_Unlocked` nao e arvore nenhuma.
	/// ==================================================================================================
	/// </summary>
	private static int IndiceDaVocacao(SkillCatalog cat, string path, string[] vocacao)
	{
		for (int i = 0; i < vocacao.Length; i++)
		{
			Skill? alvo = cat.Get(vocacao[i]);
			if (alvo is { Arvore: true })
			{
				if (Array.Exists(alvo.Galhos, g => string.Equals(g, path, StringComparison.OrdinalIgnoreCase)))
					return i;
				continue;
			}
			if (path.StartsWith(vocacao[i], StringComparison.OrdinalIgnoreCase)) return i;
		}
		return int.MaxValue;
	}

	// =====================================================================
	// AS FORMAS
	// =====================================================================
	/// <summary>
	/// LIBERA A ESCADA DESTE NPC. Chamada pelo servidor DEPOIS do corpo existir, porque o
	/// <see cref="PerfilDeFormas"/> e derivado dele -- e `Perfil()` e o funil unico dos gates
	/// (GameServer.Formas.cs:37). Montar um perfil aqui seria a segunda copia, e a segunda copia
	/// e a que discorda um dia.
	///
	/// ============================ SOBE E DESCE, E NAO "ESCREVE AS FORMAS" ============================
	/// Ela ENTRA em cada degrau (o que LIBERA a forma e consome a estreia da cinematica) e volta pra
	/// base no fim. Poderia escrever direto no `Liberadas`; nao escreve, porque `Proxima()` e o
	/// mesmo seletor da tecla C e ele SO oferece o que `Avaliar()` aprova -- BP, maestria, degrau
	/// anterior, linha aberta, ki divino. Andando a escada de verdade, um NPC nunca tem uma forma
	/// que um jogador daquele BP nao teria.
	///
	/// A MAESTRIA E POSTA ANTES DE CADA PASSO porque ela E o que abre o degrau seguinte
	/// (`PedeMaestria`, EstadoDeForma.cs:262). Sem ela a escada para no SSJ1 pra sempre.
	/// ============================================================================================
	/// </summary>
	public static int AbrirFormas(EstadoDeForma est, MoldeDeNpc molde, double bpBase, PerfilDeFormas perfil,
								  ulong semente = 0)
	{
		int abertas = 0;

		// A FERA E SORTEADA ANTES DA ESCADA, porque o molde tem a palavra final: um chefe que liste
		// `oozaru` em `formas` sobrescreve o sorteio com a `maestria` do arquivo, no laco logo abaixo.
		SortearAMaestriaDaFera(est, perfil, semente);

		// as cravadas primeiro: o chefe que precisa de uma forma que a escada nao daria
		foreach (string id in molde.Formas)
		{
			if (Catalogo.Def(id) == null) continue;
			est.Entrar(id);
			est.Maestria.Por(id, molde.Maestria);
			abertas++;
		}

		if (molde.EscadaAutomatica)
			// teto de voltas: a escada mais longa do jogo tem menos de dez degraus, e um `while`
			// sem teto num catalogo mal editado seria um servidor travado no boot
			for (int i = 0; i < 40; i++)
			{
				FormaDef? d = est.Proxima(bpBase, perfil) ?? DespertarNaBiografia(est, bpBase, perfil);
				if (d == null) break;
				est.Entrar(d.Id);
				est.Maestria.Por(d.Id, molde.Maestria);
				abertas++;
			}

		// ELE COMECA NA BASE. Ter a forma e estar nela sao coisas diferentes -- e a diferenca e o
		// que o dono pediu pro Freeza de Vegeta.
		est.Entrar(Catalogo.IdBase);
		return abertas;
	}

	/// <summary>
	/// ============================ QUANTO ESTE NPC DOMA O MACACO -- SORTEADO NO NASCIMENTO ============================
	/// Pedido do dono, literal: *"eles tem MAESTRIA ALEATORIA ao serem criados entao eles podem
	/// CONTROLAR OU NAO direito o oozaru"*.
	///
	/// **POR QUE ELA NAO VINHA DE GRACA COM O RESTO.** O <see cref="AbrirFormas"/> escreve
	/// `molde.Maestria` em cada degrau que ele ABRE, e o Oozaru nao e um degrau: ele e um estado
	/// PARALELO, fora da escada (ver o cabecalho de `Core/Forms/Oozaru.cs`), e o `Catalogo` ainda o
	/// marca como `NaoSeSobePraEla`. Resultado medido antes desta funcao existir: `Maestria.De("oozaru")`
	/// valia **0 pra todo NPC do jogo** -- ou seja, todo Saiyajin do mundo perderia as redeas nos
	/// primeiros seis segundos de macaco, sempre, e o pedido do dono ("controlar OU NAO") so teria
	/// metade.
	///
	/// **POR SEMENTE E NAO POR `Random`**, como todo o resto deste arquivo: dois servidores com a mesma
	/// semente produzem o mesmo NPC, e o mesmo Saiyajin renasce com o mesmo dominio sobre a propria
	/// fera. Um `Random` global faria o mesmo corpo ser dono da fera num reinicio e refem dela no
	/// seguinte, sem nada em jogo explicando.
	///
	/// **UNIFORME DE 0 A 100, E O 100 ESTA DENTRO.** A curva de controle e `duracao * f²`
	/// (`Oozaru.SegundosDeControle`), entao um uniforme ja produz a paisagem que o dono descreveu: a
	/// maioria segura a fera por uma fracao da forma e a perde, e ~1 em 100 nasce com ela DOMADA
	/// (`DominouAFera`, prazo infinito) e luta como ele mesmo o macaco inteiro. Enviesar pra baixo
	/// "pra ficar mais raro" seria inventar uma regra que o dono nao pediu sobre um sorteio que ele
	/// pediu.
	///
	/// **SO DE QUEM PODE VIRAR.** Escrever maestria de macaco num Namekuseijin nao quebraria nada
	/// (`MaestriaDaFera` so e lido dentro da forma), mas seria dado morto num livro que a aba Formas
	/// LE -- e dado morto e o que este port mais pagou caro. O crivo e o mesmo do rabo
	/// (`GameServer.Combat.TemRabo`): Saiyajin puro e mestico.
	///
	/// **O DOURADO FICA EM ZERO**, e de proposito: ele exige linhagem Primal, o SSJ1 DOMINADO e a porta
	/// de BP pessoal (`Oozaru.PodeDourado`) -- e um NPC que cumpra os tres e um chefe, cuja ficha e
	/// escrita a mao no `npcs.json`. Sortear dominio sobre uma fera que 99,9% dos corpos nunca vao ver
	/// seria sortear no vazio.
	/// ==========================================================================================================
	/// </summary>
	private static void SortearAMaestriaDaFera(EstadoDeForma est, PerfilDeFormas perfil, ulong semente)
	{
		// SEMENTE ZERO = SEM SORTEIO -- a mesma convencao do `Temperamento.Montar`, e as bancadas que
		// medem a RECEITA (e nao o sorteio) contam com ela: molde cru, numeros do arquivo, sem tempero.
		if (semente == 0) return;

		if (!string.Equals(perfil.Raca, "Saiyan", StringComparison.OrdinalIgnoreCase)
			&& !string.Equals(perfil.Raca, "Halfbreed", StringComparison.OrdinalIgnoreCase)) return;

		// `Next(0, 101)` -- inteiro de 0 a 100 INCLUSIVE. Inteiro e nao fracao porque este numero
		// aparece em log e em aba ("dominio 43% de 100%"), e um 43,271948% nao diz mais nada.
		est.Maestria.Por(Forms.Oozaru.IdRegular, Sorteador(semente, "maestria_oozaru").Next(0, 101));
	}

	/// <summary>
	/// ============================ A FICHA E BIOGRAFIA, E A RAIVA E UM MOMENTO ============================
	/// A escada automatica travava no primeiro degrau de TODO Saiyajin, e a bancada pegou: com 1e13 de
	/// BP, zero formas abertas.
	///
	/// A razao e legitima e nao e um bug do gate: o despertar do tronco Saiyajin cobra FURIA
	/// (`RaivaExigida`, Formas.cs:2141 -- e a regra do dono, ver amigo morto/nocauteado), e um NPC
	/// recem-sorteado nunca esta em luto. O gate estava certo; a pergunta e que estava errada.
	///
	/// Um NPC nao esta despertando AGORA -- ele **ja despertou em algum momento do passado dele**, e a
	/// ficha esta contando a vida que ele teve, nao o instante em que nasceu. Entao o que se concede
	/// aqui e exatamente o que o `Liberadas` significa no jogador: o `hasbeast` do original, pago uma
	/// vez e nunca mais (ver o passo 9 do `EstadoDeForma.Avaliar`, que explica por que cobrar a raiva
	/// toda vez seria outra regra, e pior).
	///
	/// **SO A RAIVA E CONCEDIDA.** Poder, maestria, degrau anterior, linha aberta, linhagem, classe,
	/// ki divino e energia continuam sendo cobrados pelo `Avaliar` normal -- se a recusa for qualquer
	/// outra, esta funcao devolve nulo e a escada para ali. E o unico gate que se perdoa e o unico que
	/// mede um ESTADO EMOCIONAL DE AGORA em vez de uma conquista.
	///
	/// E quem NAO quer isso ja tem como dizer: `escadaAutomatica: false`. Um saibaman nunca despertou
	/// nada, e o molde dele diz isso em uma linha -- nao precisa de um campo novo.
	/// ==================================================================================================
	/// </summary>
	private static FormaDef? DespertarNaBiografia(EstadoDeForma est, double bpBase, PerfilDeFormas perfil)
	{
		FormaDef? melhor = null;
		double melhorMult = 0;

		foreach (FormaDef d in Catalogo.Todas)
		{
			if (d.Id == est.Atual || d.Id == Catalogo.IdBase) continue;
			if (est.Avaliar(d.Id, bpBase, kiFracao: 1, caido: false, perfil) != RecusaForma.SemFuria) continue;

			double m = Catalogo.Multiplicador(d.Id, est.Maestria, perfil, est.CombateSegundos);
			if (m <= melhorMult) continue;
			melhorMult = m;
			melhor = d;
		}

		// LIBERAR ja e o bastante: com a forma em `Liberadas`, o proprio `Avaliar` para de cobrar a
		// furia (`!Despertou(d.Id)`) e o degrau passa a sair pelo caminho normal.
		if (melhor != null) est.Liberar(melhor.Id);
		return melhor;
	}

	// =====================================================================
	// A NORMALIZACAO -- sem ela o poder ANUNCIADO nao e o poder SENTIDO
	// =====================================================================
	/// <summary>
	/// Poe o corpo no estado que o `powerlevel()` chama de "inteiro", pra o BP expresso bater com o
	/// BP da ficha.
	///
	/// E a normalizacao do `init_citizen` (PlanetPopulation.dm:324-335) e do `bev_pin_bp`
	/// (BossEvents.dm:230), e o comentario de la explica o que ela conserta: `staminadeBuff` so era
	/// escrito pelo `CheckNutrition`, que e gated por client -- entao TODO NPC ficava no default,
	/// `staminaratio` caia pra 0,3 e o BP expresso deflacionava pra 0,3x. Era o bug do "Sense %%".
	///
	/// Este port ja nasce com `staminadeBuff = 100` (Fighter.cs:41), mas a normalizacao continua
	/// necessaria pelos outros tres: Ki cheio (`kiratio`), folego cheio e raiva calma
	/// (`angerBuff = Anger/100`). E ela vem DEPOIS do `Statify`, senao encheria um tanque cujo
	/// tamanho ainda ia mudar.
	/// </summary>
	public static void Normalizar(Fighter f)
	{
		f.Statify();
		f.Ki = f.MaxKi;
		f.stamina = f.maxstamina;
		f.staminadeBuff = 100;
		f.CurrentNutrition = Nutricao.TanqueInicial;
		f.Anger = 100;
		f.HP = 100;
		f.PowerLevel();
	}

	// =====================================================================
	// O GERADOR
	// =====================================================================
	/// <summary>
	/// UM GERADOR POR CAMPO, derivado de (semente + nome do campo). Ver o cabecalho -- e o mesmo
	/// desenho do <see cref="LimiaresPessoais"/>, e existe pelo mesmo motivo: acrescentar um
	/// sorteio novo amanha nao pode mexer nos que ja existem.
	/// </summary>
	public static Random Sorteador(ulong semente, string campo)
	{
		ulong h = Espaco.Misturar(semente, Espaco.Hash64(campo), 0x4E50_435F_5345_4544UL);
		return new Random(unchecked((int)(h ^ (h >> 32))));
	}

	private static string Escolher(string[] opcoes, ulong semente, string campo, string padrao) =>
		opcoes.Length == 0 ? padrao : opcoes[Sorteador(semente, campo).Next(opcoes.Length)];
}
