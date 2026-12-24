using Godot;
using Jandirus.Core.Ai;
using Jandirus.Core.Combat;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// O CLONE E OS CORPOS QUE O SERVIDOR DIRIGE.
///
/// ============================ A PORTA DA MENTE MUDOU DE ARQUIVO ============================
/// `EntrarNaMente`/`SairDaMente` moraram aqui enquanto "a mente" e "o clone" eram a mesma coisa. Com
/// a Camada 2 elas deixaram de ser: ha gente na mente sem clone nenhum (o visitante), e ha corpo
/// erguido pela mente que nao e clone (o chefe convocado). As regras do LUGAR foram pra
/// `GameServer.Mente.cs`; o que ficou aqui e o CORPO -- o reflexo e quem o dirige.
/// ======================================================================================
///
/// O clone e o primeiro NPC do port, e ele existe por uma razao de desenho: treinar sozinho socando
/// o ar funciona, mas nao ENSINA -- ninguem aprende a apara, a mira e a distancia sem alguem do
/// outro lado. O clone e o oponente que sempre esta disponivel, e como ele e uma copia exata, a luta
/// mede exatamente a sua habilidade e nao a diferenca de poder.
///
/// O CLONE JOGA PELAS MESMAS REGRAS. Ele nao teleporta, nao atravessa parede e nao bate mais
/// rapido que a cadencia: o cerebro (<see cref="Cerebro"/>) so decide o que APERTAR, e quem move
/// e quem resolve o golpe sao as mesmas funcoes do jogador. NPC que anda por fora das regras e a
/// origem do bug que ninguem reproduz.
/// </summary>
public partial class GameServer
{
	/// <summary>
	/// O CLONE. Copia a ficha inteira e o corpo -- ele E voce, com a mesma velocidade, a mesma
	/// cadencia e o mesmo poder.
	///
	/// A ficha e copiada por VALOR (uma instancia nova), nao compartilhada: se os dois
	/// apontassem pro mesmo <see cref="Fighter"/>, bater no clone tiraria a SUA vida.
	///
	/// O QUE ELE COPIA MORA NUM LUGAR SO -- <see cref="EspelharODono"/> --, e o nascimento e apenas o
	/// PRIMEIRO chamador dele: o segundo e a volta do reflexo derrotado. Ver o cabecalho de la.
	/// </summary>
	private ServerPlayer CriarClone(ServerPlayer dono, ZoneKey zona, Jandirus.Core.Social.Conhecido? lembranca = null)
	{
		var clone = new ServerPlayer
		{
			Id = _nextId++,
			Peer = null,                       // e o que faz dele um NPC
			// (2026-10-27, o pedido 124c) A LEMBRANCA DE UM JOGADOR (`lembranca`) e este mesmo corpo de treino com o nome, a raca, o genero
			// e a cara DELE -- de quando o vi (`Conhecido.AparenciaVista`); o poder entra depois do espelho, mais abaixo.
			Name = (lembranca?.Nome ?? dono.NomeVisto) + " (mente)",
			Disfarce = lembranca == null ? DisfarceDaCopia(dono, dono.NomeVisto + " (mente)") : null,   // (2026-12-24, o pedido 484) a visita da mente o ve
			Zone = zona,
			Pos = dono.Pos + new Vec2(DistanciaDoOponente, 0),
			Race = lembranca is { Raca.Length: > 0 } && lembranca.Raca != "?" ? lembranca.Raca : dono.Race,
			Class = dono.Class,
			// `SpeedStat` NAO E COPIADO do dono desde que o nascimento virou funcao unica: quem o
			// calcula e o `PorNoMundo`, a partir do `Espeed` da ficha -- que e a mesma ficha, entao
			// o numero e o mesmo. Copiar um campo derivado e como ele envelhece.
			// COPIA, e nao a mesma instancia. Dono e clone dividiam o MESMO objeto (e a mesma lista
			// de roupa): tingir uma peca num aparecia no outro, e o `Sanear` de um reescrevia a
			// lista do outro. O `Copiar()` existia pra isto e nunca tinha sido chamado.
			Visual = lembranca?.AparenciaVista?.Copiar() ?? VisualDaCopia(dono),
			Genero = lembranca is { Genero.Length: > 0 } && lembranca.Genero != "?" ? lembranca.Genero : GeneroDoCorpo(dono),
			Planeta = dono.Planeta,
			Idade = IdadeDoCorpo(dono),   // (2026-12-23, o pedido 482) o reflexo e do corpo em uso, tambem na posse do Neo Tuffle
			// (2026-12-22, o pedido 481) a lembranca tem o corpo de quem ela lembra; a ficha antiga, sem idade, lembra um adulto
			IdadeDoRosto = lembranca == null ? null : lembranca.IdadeVista ?? Jandirus.Core.Races.Envelhecimento.MaioridadeDoCorpo,
			TamanhoDoRosto = lembranca?.TamanhoVisto,
			BebeRestanteS = lembranca == null ? dono.BebeRestanteS : 0,   // (2026-12-23, o pedido 482) a copia do bebe e um bebe
			LastInputMs = NowMs(),

			// ============================ O REFLEXO TEM TEMPERO PROPRIO NO DM, E O PORT USAVA O DE FABRICA ============================
			// **LITERAL**: `behavior_vals = list(90, 70, 0, 70)` (`MindMeditate.dm:319`), com o
			// comentario do autor -- *"destemido, agressivo, SEM misericordia (e a sua sombra...)"*.
			// Sao coragem 90, furia 70, bondade 0 e logica 70, e a conversao e a MESMA do
			// `Temperamento` (que nao da pra chamar aqui: ele parte de um molde do `npcs.json`, e o
			// reflexo nao tem molde -- ele e a ficha do dono).
			//
			// Ele nascia com `new Cerebro()`, ou seja o tempero medio de fabrica (o equivalente a
			// 50 em tudo). A diferenca que mais importa e a CORAGEM: com a fuga portada, um reflexo
			// de coragem 50 comecaria a correr do dono no fim de um treino apertado -- e a sombra de
			// alguem nao foge. O numero 90 do original ja dizia isso antes de a fuga existir.
			// ==================================================================================================================
			Cerebro = new Cerebro
			{
				VidaCautelosa = 0.9 * (1 - 0.90),   // coragem 90: praticamente nao recua, nunca foge
				ChanceDePesado = 0.10 + 0.5 * 0.70, // furia 70
				Inteligencia = 0.70,                // logica 70
				Disciplina = 0.70,
			},
			DonoDoClone = dono.Id,
			Ficha = new Fighter(),
		};

		// O ESPELHO E CHAMADO COM O CORPO NA MAO e nao dentro do inicializador, porque ele escreve nos
		// DOIS lados: a ficha e o pino (`BpDaMente`). Ver <see cref="EspelharODono"/>.
		EspelharODono(clone, dono.Ficha);

		// (2026-10-27, o pedido 124c) A LEMBRANCA DE UM JOGADOR: a raca e o poder DELE de quando o vi (o expresso, como o do reflexo e o
		// seu). Sem a foto do poder (ficha de antes), fica o seu. O pino acompanha, pelo mesmo motivo do espelho.
		if (lembranca != null)
		{
			clone.Ficha.Race = clone.Race;
			// (2026-12-23, o pedido 482) o poder visto ja tem a idade DELE dentro: com a de quem lembra ela contava outra vez, e na raca do lembrado
			if (lembranca.PoderVisto > 0)
				clone.Ficha.Idade = Jandirus.Core.Races.Envelhecimento.NoMaximoOAuge(clone.Race, Jandirus.Core.Races.Envelhecimento.IdadeAdulta);
			clone.Ficha.BP = Math.Max(lembranca.PoderVisto > 0 ? lembranca.PoderVisto : dono.Ficha.ExpressoSemAVelhice, 1);
			clone.Ficha.Statify();
			clone.Ficha.Ki = clone.Ficha.MaxKi;
			clone.Ficha.PowerLevel();
			clone.BpDaMente = clone.Ficha.BP;
		}

		// A SEQUENCIA DE NASCER UM CORPO SEM DONO E UMA FUNCAO SO (`GameServer.Npc.cs`): statify,
		// velocidade, corpo, entrar no `_players` e na lista da zona, gravidade do chao. Era escrita
		// aqui e na bancada de convivio, e a fabrica de NPC seria a terceira copia.
		PorNoMundo(clone);

		// ============================ O QUE O REFLEXO HERDA DO LIVRO: **A IMAGEM REMANESCENTE, E SO ELA** ============================
		// O dono: *"n tive um ZANZOCLASH com meu clone, acho q ele N PEGA MINHAS SKILLS (oq deveria
		// acontecer)"*. Ele viu o sintoma certo -- o embate exige Afterimage nos DOIS
		// (`GameServer.ZanzoClash.cs`: `a.Livro?.Sabe(...) != true || d.Livro?.Sabe(...) != true`) e o
		// reflexo nascia com o livro VAZIO, entao a condicao nunca fechava.
		//
		// ---- MAS "HERDAR AS SKILLS" INTEIRAS NAO E O QUE O DM FAZ, E O LIVRO VAZIO TINHA RAZAO ESCRITA ----
		// A razao esta duas funcoes abaixo, no <see cref="EspelharODono"/>: o BP do reflexo e o
		// **expresso** do dono (`C.mind_seed_bp = max(round(M.expressedBP),1)`, `MindMeditate.dm:254`),
		// ou seja **ja inclui a forma atual**. Isso so pode entrar como BP BASE dele porque ele nao tem
		// forma nenhuma pra multiplicar por cima -- e quem destrava forma e a skill. Copiar o livro
		// inteiro daria um reflexo que entra em SSJ3 sobre um BP que ja e o de SSJ3: a forma contada
		// duas vezes, e o "treine contra voce mesmo" virando um oponente 20x mais forte que voce.
		//
		// ---- E O DM RESOLVE ISSO EXATAMENTE ASSIM: A MAO, UMA FLAG SO ----
		// `MindMeditate.dm:276`: **`C.haszanzo = M.haszanzo`**. Ele nao copia a lista de skills; ele
		// copia, na mao, o unico bit de skill que o ZanzoClash le -- junto com `C.kiskill = M.kiskill`
		// (`:261`, que o `EspelharODono` ja porta) e `C.isBlaster = 1` (`:279`). O port so tinha deixado
		// esse bit de fora, e ele e literalmente a linha que o dono sentiu falta.
		//
		// ---- O QUE SE PERDE, DE PROPOSITO ----
		// O reflexo continua sem tecnica (o `UsarHabilidade` e barrado pelo livro), sem os buffs de
		// `after_learn` -- que nem sao derivados do livro: quem os aplica e o `AplicarEfeitos`, e ele
		// nao roda aqui -- e sem transformacao. Ele e voce em CONDICOES DE TREINO: mesmo poder, mesma
		// cadencia, mesmo corpo, punhos e velocidade. O que ele ganha agora e a miragem do arranque
		// (mesmo campo) e o direito de entrar no embate.
		// ==============================================================================================================================
		clone.Livro = new Jandirus.Core.Skills.SkillBook();
		if (dono.Livro?.Sabe(PathDoZanzoken) == true) clone.Livro.Dar(PathDoZanzoken);
		clone.Ficha.zanzoDesligado = dono.Ficha.zanzoDesligado;   // (o bit que o `Afterimage_Toggle` alterna: e o MESMO `haszanzo` da linha do DM)
		clone.Combate.Letal = false;   // a mente nao decepa membro nem mata: e treino

		// ============================ A FICHA DELE SAI PELA PORTA DE TODO CORPO NOVO ============================
		// Sem ela o dono luta contra um corpo que nao foi vestido. Ate 2026-10-08 esta linha era um
		// `MandarLook(dono, clone)`: um SEGUNDO escritor do `S2C.PeerLook`, deste arquivo, do tempo em que
		// o pacote acabava na aparencia. O campo seguinte (o tipo de fusao, ver `PacoteDeAparencia`) entrou
		// so no escritor principal, e o cliente passou a ler um byte que este caminho nao mandava. Como o
		// leitor do LiteNetLib nao confere o fim do pacote, o resultado dependia do buffer: do tamanho
		// exato o tratador estourava e o reflexo ficava SEM FICHA (invisivel e sem nome -- do Saiyajin
		// sobrava o rabo, que vem do snapshot); maior, ele lia a sobra de outro pacote como tipo de fusao.
		// As duas coisas na mesma rodada, fotografadas pela `--diagreflexo` (`Client/RoboDoReflexo.cs`).
		//
		// `TrocarAparencias` e por onde passa todo corpo que comeca a existir numa zona (o NPC, o corpo
		// largado, o cadaver): UM escritor, e recebe quem estiver no bolso -- o dono hoje, e um visitante
		// no dia em que a mente erguer alguem com ele la dentro. As metades de volta (a zona pro reflexo,
		// a mochila dele) nao mandam nada: ele nao tem `Peer`.
		//
		// O QUE ESSA PORTA MANDA DESTE CORPO, DECLARADO: o nome, a raca, o genero e a aparencia DELE --
		// `NomeVisivel`/`VisualVisivel` so desviam de quem veste uma fusao ou um disfarce, e o reflexo nao
		// veste nenhum dos dois, entao sao os campos crus do inicializador la em cima -- e tipo de fusao
		// ZERO: ele nao e dois corpos, e o portao do byte e o `LookDeFusao`, que nele e nulo.
		//
		// O QUE ELE COPIA DO DONO NAO MUDOU NESTE CONSERTO, E DIVERGE DO DM: aqui e a ficha de save
		// (`dono.Visual`, `dono.Name`); la o reflexo e `C.name = M.name` e `C.appearance = M.appearance`
		// (`MindMeditate.dm:239`, `:243`), a cara que o mundo ve NAQUELE instante. Um dono fundido ou
		// disfarcado encontra aqui o proprio rosto de verdade, e no DM encontraria a mascara.
		// ======================================================================================================
		TrocarAparencias(clone);
		return clone;
	}

	/// <summary>
	/// ============================ O REFLEXO E O DONO **AGORA**, INTEIRO ============================
	/// A unica funcao que ANCORA a ficha do reflexo, e ela e chamada do nascimento (<see cref="CriarClone"/>)
	/// -- ate o pedido 124c (2026-10-27) tambem de cada volta dele do chao, que saiu junto com a volta. Ela
	/// tambem escreve o PINO (<see cref="ServerPlayer.BpDaMente"/>), que e o que segura o numero entre
	/// uma ancoragem e a seguinte -- ver o re-pino no <see cref="TicarUmCorpo"/>.
	///
	/// Nao ha `Clone()` no <see cref="Fighter"/> e escrever um a mao seria a mesma lista de campos que
	/// ja deu errado no save -- por isso o save serializa o objeto inteiro. Aqui o que interessa e o
	/// PODER e a energia; buff temporario e estado de luta o reflexo comeca do zero, que e o certo:
	/// ele e voce em condicoes de treino.
	///
	/// ============================ O BP E O **EXPRESSO** DO DONO, e nao o base ============================
	/// **LITERAL**: `C.mind_seed_bp = max(round(M.expressedBP), 1)` seguido de `C.BP = C.mind_seed_bp`
	/// (`MindMeditate.dm:254-255`), com o comentario do autor ao lado -- *"espelho dos stats de
	/// combate, com o MESMO poder expresso (forma atual inclusa)"*.
	///
	/// Aqui isso era `BP = f.BP`, o poder BASE, e a diferenca aparecia na hora em que o sistema mais
	/// importa: quem entrava na mente em SSJ3 encontrava um reflexo na forma base, com um vigesimo do
	/// seu poder, e o "desafio e VOCE MESMO" virava um saco de pancada. O reflexo nao tem forma
	/// nenhuma (o <see cref="Jandirus.Core.Skills.SkillBook"/> dele nasce com **uma unica entrada**, a
	/// Imagem Remanescente -- ver o <see cref="CriarClone"/> --, e nenhuma forma sai dela, entao
	/// `formBuff` e 1) -- e por isso o expresso do dono pode entrar como BASE dele sem contar a forma
	/// duas vezes. **Esta e a linha que proibe copiar o livro inteiro**, e o motivo esta escrito la.
	/// ================================================================================================
	///
	/// ============================ A RACA E A IDADE ENTRAM, E ELAS FALTAVAM ============================
	/// `Fighter.Race` e `Fighter.Idade` nao eram copiados, e nenhum dos dois e enfeite:
	/// `PowerLevel` calcula `AgeDiv = PoderDaIdade(Race, Idade, dead)` (`Fighter.Power.cs`), entao o
	/// reflexo de um Namekiano de 300 anos vinha com o divisor de um generico de 18. Ninguem veria
	/// isso como erro; veria como "meu clone e mais fraco do que eu" -- que e o sintoma mais dificil
	/// de rastrear que este sistema pode ter.
	/// ============================================================================================
	///
	/// "INTEIRO" e o resto: vida cheia, Ki cheio, folego cheio, barriga cheia e raiva calma -- os
	/// `C.HP = 100`, `C.Ki = C.MaxKi`, `C.stamina = C.maxstamina`, `C.currentNutrition = 100` e
	/// `C.Anger = 100` do `spawn_clone` (`:267-275`), no mesmo lugar de proposito: o estado com que
	/// ele NASCE e o estado com que ele VOLTA, e uma lista escrita duas vezes divergiria na primeira
	/// linha nova.
	/// </summary>
	private static void EspelharODono(ServerPlayer corpo, Fighter dono)
	{
		Fighter reflexo = corpo.Ficha;
		reflexo.Race = dono.Race;
		reflexo.Class = dono.Class;
		reflexo.Idade = dono.IdadeDaCopia;

		// (2026-12-02, o pedido 281) sem a velhice do dono: o reflexo tem a idade dele e a sente pela propria ficha (2026-12-03, o pedido
		// 282: a velhice inteira, a queda lenta depois do auge tambem)
		reflexo.BP = Math.Max(dono.ExpressoSemAVelhice, 1);
		reflexo.BPMod = dono.BPMod;

		reflexo.physoff = dono.physoff; reflexo.physdef = dono.physdef; reflexo.technique = dono.technique;
		reflexo.kioff = dono.kioff; reflexo.kidef = dono.kidef; reflexo.kiskill = dono.kiskill;
		reflexo.speed = dono.speed; reflexo.magiskill = dono.magiskill;
		reflexo.physoffMod = dono.physoffMod; reflexo.physdefMod = dono.physdefMod;
		reflexo.techniqueMod = dono.techniqueMod;
		reflexo.kioffMod = dono.kioffMod; reflexo.kidefMod = dono.kidefMod; reflexo.kiskillMod = dono.kiskillMod;
		reflexo.speedMod = dono.speedMod; reflexo.magiMod = dono.magiMod;
		reflexo.NascerNoTamanho(dono.tamanhoNosMods);   // (2026-12-23, o pedido 482)

		reflexo.HP = 100;
		reflexo.KO = false;
		reflexo.dead = false;
		reflexo.maxstamina = dono.maxstamina;
		reflexo.stamina = dono.maxstamina;
		reflexo.staminadeBuff = 100;
		reflexo.Anger = 100;

		// `Statify` ANTES do Ki e da barriga: e ele quem escreve `MaxKi` e o metabolismo de que o
		// tanque depende. Encher primeiro seria encher o tanque do tique anterior.
		reflexo.Statify();
		reflexo.Ki = reflexo.MaxKi;
		reflexo.CurrentNutrition = Jandirus.Core.Stats.Nutricao.Tanque(reflexo.Metabolism);

		// O `powerlevel()` do DM na mesma sequencia (`:273`): sem ele o `expressedBP` do reflexo fica
		// um tique atrasado, e quem le o poder dele -- o Sense, o dano, a decisao do proprio cerebro --
		// leria o poder de antes da reancoragem.
		reflexo.PowerLevel();

		// O PINO -- o `mind_seed_bp` (ver <see cref="ServerPlayer.BpDaMente"/>). Escrito DEPOIS da
		// conta e a partir do que ficou na ficha, e nao do argumento: se um dia o espelho passar a
		// arredondar ou a limitar o BP, o pino acompanha sozinho em vez de guardar o numero que a ficha
		// nao aceitou -- e o reflexo seria puxado, tique a tique, pra um valor que ele nunca teve.
		corpo.BpDaMente = reflexo.BP;
	}

	/// <summary>
	/// O TICK DE TODO CORPO QUE O SERVIDOR ESTA DIRIGINDO. Pensa e executa. Roda no tick CHEIO,
	/// junto com o combate, porque a decisao mexe em movimento e o movimento e por dt.
	///
	/// ============================ DOIS CASOS, UM SO EXECUTOR ============================
	/// Ate aqui "ter cerebro" e "ser clone" eram a mesma coisa, e o laco lia `DonoDoClone` como se
	/// fosse parte da definicao de NPC. O Oozaru sem controle e o segundo caso: um corpo com PEER
	/// -- um jogador de verdade, logado, olhando pra tela -- que o servidor dirige porque a fera
	/// nao obedece ninguem.
	///
	/// O que muda entre os dois e SO O ALVO e a faxina; movimento, guarda e golpe sao a mesma
	/// dezena de linhas la embaixo, e tem que continuar sendo: o clone ja existe justamente pra
	/// nao haver uma segunda fisica pra quem nao e jogador ("um NPC que se move por fora das
	/// regras vira o bug que ninguem reproduz"). Escrever uma IA nova pro macaco criaria essa
	/// segunda fisica pela porta dos fundos.
	/// ================================================================================
	/// </summary>
	/// <summary>
	/// O BUFFER DOS CORPOS DIRIGIDOS, reusado a cada tique.
	///
	/// ============================ ERA UM `Where().ToList()` A 30 Hz ============================
	/// A lista a parte E necessaria (o `Atacar` pode matar e mexer nas colecoes no meio da volta),
	/// mas ela era ALOCADA de novo 30 vezes por segundo, varrendo TODOS os jogadores -- inclusive
	/// num servidor sem nenhum corpo dirigido, onde o resultado e sempre vazio. Com 20 NPCs numa
	/// zona isso e lixo constante pro coletor, e o custo cresce com a quantidade de gente ONLINE e
	/// nao com a de NPCs.
	///
	/// O `Cerebro != null` continua sendo a unica verdade de posse: o filtro nao mudou, so parou de
	/// alocar. E `Clear()` num `List` reusado nao devolve a capacidade -- e exatamente o que se
	/// quer.
	/// ======================================================================================
	/// </summary>
	private readonly List<ServerPlayer> _dirigidos = [];

	/// <summary>
	/// AS ZONAS EM QUE HA GENTE DE VERDADE OLHANDO -- o `planet_player_count` do original
	/// (PlanetPopulation.dm:38-48), que o DM atualiza a cada 2 s varrendo so a `player_list`.
	///
	/// Reusado a cada tique como o <see cref="_dirigidos"/>, e preenchido NO MESMO laco que ele:
	/// uma segunda varredura de `_players` a 30 Hz custaria o mesmo que a IA inteira dos corpos.
	/// </summary>
	private readonly HashSet<ulong> _zonasComGente = [];

	/// <summary>
	/// O RELOGIO DO MUNDO, em segundos SIMULADOS -- o `world.time` do BYOND.
	///
	/// ============================ NAO E `NowMs()`, E A DIFERENCA APARECEU NA BANCADA ============================
	/// O passeio do habitante nasceu lendo o relogio de PAREDE (como o `RumoDaFera` ja fazia), e a
	/// bancada mediu **0 px em 3600 tiques**: um laco de tique roda 3600 vezes em menos de um segundo
	/// de parede, entao o balde de 7 s nunca virava e o comportamento era INEXERCITAVEL. O codigo
	/// podia estar quebrado que a medida seria a mesma.
	///
	/// E nao e so a bancada: o resto do tique e todo por `dt` (forma, carga, voo, combate). Um
	/// comportamento por relogio de parede anda mais devagar num servidor com tique atrasado e mais
	/// rapido num acelerado -- que e o oposto do que "1 tile a cada 20 segundos DE JOGO" quer dizer.
	/// O `sleep()` do DM tambem conta tiques do mundo, nao segundos do sistema operacional.
	/// ======================================================================================================
	/// </summary>
	private double _relogioDoMundo;

	private void TickDosCorposSemDono(double dt)
	{
		_relogioDoMundo += dt;
		_tiquesDosCorpos++;
		_dirigidos.Clear();
		_zonasComGente.Clear();
		foreach (ServerPlayer p in _players.Values)
		{
			// (2026-12-24, o pedido 483) O hospede do Neo Tuffle so assiste, tambem quando e a IA que o dirige (o Majin que enlouquece la dentro).
			if (p.Cerebro != null && !HospedeEscondido(p)) _dirigidos.Add(p);

			// SO JOGADOR CONTA. Um planeta cheio de NPC continua sendo um planeta vazio pra esta
			// pergunta -- e o `if(!P || !P.client...)` do `planet_activity_loop`. Sem isso os cidadaos
			// manteriam uns aos outros acordados pra sempre, que e o oposto do anti-lag. E o boneco de
			// quem esta meditando tambem nao acorda a zona: o dono dele ja esta la, pelo proprio corpo.
			//
			// ============================ E MORTO CONTA, e antes nao contava ============================
			// A linha nasceu com um `&& !p.Ficha.dead`, e ele era um DEFEITO VISIVEL: morrer leva ~15 s
			// ate o corpo ir pra mesa do Enma, e durante esses 15 s a zona ficava "vazia" com o dono
			// dela olhando pra tela. O vilarejo inteiro virava estatua no exato instante em que o
			// jogador caia -- o oposto do pedido do dono (*"planetas q os jogadores estao os npcs podem
			// agir EM TEMPO REAL"*), e um caso em que o anti-lag DEGRADA quem esta vendo.
			//
			// A pergunta aqui e "ha uma tela mostrando esta zona?", e nao "ha alguem em condicoes de
			// lutar". Quem morreu continua com a tela ligada. Quem NAO conta continua nao contando --
			// o crivo e o `EhJogador` (`Core/Npc/Gente.cs`), que ja corta o boneco largado, o reflexo da
			// mente e todo NPC; morrer nao deixa de ser gente.
			// ======================================================================================
			if (EhJogador(p)) _zonasComGente.Add(p.Zone.Hash);
		}

		// QUEM ACABOU DE ESVAZIAR fica marcado aqui, e so aqui -- ver `GameServer.Embaralho.cs`.
		MarcarZonasQueEsvaziaram();

		foreach (ServerPlayer npc in _dirigidos)
		{
			// ============================ MOB-ZUMBI: A CADA VOLTA, DE NOVO ============================
			// A volta anterior pode ter matado este corpo, tirado o cerebro dele (a posse venceu) ou
			// removido o clone. O DM pagou este defeito caro (`NPCAI.dm:751` -- laco segurando mob ja
			// deletado) e a receita de la e a mesma: **todo laco confere `loc`/vida a cada volta**.
			// Aqui `loc` e "ainda esta no `_players`", e "vida" e o cerebro continuar sendo dele.
			// =====================================================================================
			if (npc.Cerebro == null || !_players.ContainsKey(npc.Id)) continue;

			// ============================ O TIQUE BARATO DE QUEM ESTA LONGE ============================
			// Habitante a mais de `raioDeAtencaoTiles` de TODO jogador da zona pensa um tique a cada
			// `divisorDeLonge` -- e o relogio da MENTE anda os N tiques de uma vez, pra conversa,
			// treino e spar continuarem durando os segundos da config. So o passo fica mais lento
			// (ele e por tique), e a essa distancia ninguem ve. Zona sem jogador nem chega aqui com
			// custo: o `MenteDormindo` la dentro devolve na primeira linha. Ver `GameServer.Rotina.cs`.
			// ==========================================================================================
			double dtDaMente = dt;
			if (LongeDeTodos(npc))
			{
				// (v0.3.0) A MARCA DO FIO: longe NESTE tique. O snapshot so manda este corpo no tique em que ele pensa -- a
				// mesma fase da linha de baixo. Ver `GameServer.CorposDoSnapshot`.
				npc.LongeNoTique = _tiquesDosCorpos;
				int divisor = Math.Max(1, _rotina.DivisorDeLonge);
				if ((_tiquesDosCorpos + (ulong)npc.Id) % (ulong)divisor != 0) continue;
				dtDaMente = dt * divisor;
			}

			// ============================ UM NPC QUEBRADO NAO DERRUBA O SERVIDOR ============================
			// O `try` e POR CORPO e nunca em volta do tique. Em volta do tique ele viraria o
			// esconderijo de todo defeito da IA -- o servidor seguiria "funcionando" com a luta toda
			// errada e ninguem saberia. Por corpo, o estrago e um NPC que vira estatua, com o nome
			// dele e a excecao no console; o resto da zona nao percebe.
			// ==========================================================================================
			// (2026-10-20) O CHEFE DE SAGA NA CENA DA PROPRIA TRANSFORMACAO NAO PENSA (o Cell, o Freeza): parado, sem golpe e sem raio, ate a cena
			// acabar -- ver `ChefeParadoNaCena`
			if (ChefeParadoNaCena(npc)) { LargarOInput(npc); continue; }

			try { TicarUmCorpo(npc, dt, dtDaMente); }
			catch (Exception ex)
			{
				GD.PushError($"[server] IA de '{npc.Name}' (id {npc.Id}) quebrou e o corpo foi solto: {ex}");
				npc.Cerebro = null;
				LargarOInput(npc);
			}
		}
	}

	/// <summary>
	/// ============================ ESTE CORPO PENSA NESTE TIQUE? ============================
	/// **LITERAL**: `if(!planet_has_players(pop_planet)) sleep(150); continue` -- o
	/// `idle_wander_loop` com o comentario do autor em maiusculas, *"ANTI-LAG: planeta sem players =
	/// congela (nem anda)"* (PlanetPopulation.dm:129). E o pedido do dono com outras palavras:
	/// *"os NPCS TEREM SUA MENTE (IA) FUNCIONANDO SOMENTE QUANDO TIVER UM JOGADOR NO PLANETA"*.
	///
	/// ============================ E "DESLIGADA", E NAO "DE VEZ EM QUANDO" ============================
	/// O dono deixou os dois em aberto (*"seria DESLIGADA ou teria seus calculos chamados A CADA UM
	/// GRANDE INTERVALO"*). Desligada, e a medida diz por que: um corpo congelado custa **0,32 us**
	/// por tique aqui e acorda-lo custa **0,11 us** -- ou seja, o pensamento raro nao economizaria
	/// nada mensuravel, e ele COMPRARIA um defeito. Um cidadao que decide uma vez por minuto anda um
	/// tile e para no meio do passo; um chefe re-planeja com uma percepcao de 60 s de idade e persegue
	/// uma sombra. Comportamento incoerente sem plateia nenhuma pra apreciar a incoerencia.
	///
	/// O buraco que o intervalo grande existiria pra tapar -- *"pra n parecer q os npcs quase n se
	/// moveram"* -- e tapado por outra coisa, e de graca: o embaralho de posicoes
	/// (`GameServer.Embaralho.cs`), que faz o trabalho de cinco minutos de passeio numa conta so.
	/// ==========================================================================================
	///
	/// ============================ POR QUE SUBIR ISTO NAO MUDA O RESULTADO ============================
	/// Antes a guarda era `presa == null && zona vazia`, DEPOIS de procurar presa. Aqui ela e feita
	/// ANTES, e as duas so seriam diferentes se `PresaDoNpc` pudesse devolver alguem numa zona sem
	/// jogador. Nao pode -- as tres portas de presa exigem exatamente o que `_zonasComGente` mede:
	///
	///   * o rancor do cidadao        -- `EhJogador(quem) && quem.Zone == npc.Zone && !dead`;
	///   * a busca alargada           -- `EhJogador(o)`, no laco;
	///   * o hostil (`PresaDoHostil`) -- `EhJogador` nos dois ramos, engajada e adocao.
	///
	/// Sobra UMA que nao exige jogador: o alvo IMPOSTO PELO ROTEIRO (o `bev_prey` do DM -- o Cell
	/// atras de um androide nocauteado). Por isso ela e perguntada aqui, e ela e um `TryGetValue`.
	/// Ou seja: o resultado e o mesmo e o preco caiu de uma varredura de zona pra duas consultas.
	///
	/// **E `PresaEngajada` deixar de ser reescrito com a zona vazia nao vaza**: o unico leitor dele
	/// e o proprio `PresaDoHostil`, e ele revalida o alvo inteiro (gente, vivo, de pe, mesma zona,
	/// dentro do leash) antes de devolve-lo. Campo velho ali e indistinguivel de campo zerado.
	/// ==========================================================================================
	///
	/// Nao vale pro corpo que a MENTE ergueu (`DonoDoClone != 0`): ele so existe ao lado de um jogador,
	/// entao a zona dele tem gente por definicao -- e testar seria pagar pra confirmar o obvio no caso
	/// em que ha alguem vendo.
	///
	/// ============================ E O NPC POSSUIDO **CONGELA**, DE PROPOSITO ============================
	/// O corpo possuido de um JOGADOR nunca chega aqui (`Papel == null`, primeira linha). O de um NPC
	/// chega -- desde que a lua cheia passou a pegar Saiyajin de povoamento --, e ele obedece a mesma
	/// porta de plateia: **um Oozaru num planeta de onde o ultimo jogador acabou de sair para de agir**.
	///
	/// Isso e coerente com a decisao que deixou a lua nao TRANSFORMAR em zona vazia (ver
	/// `ALuaPegaOSaiyajin`, guarda 6), e nao prende ninguem: o `TickDoOozaru` e relogio de MUNDO e nao
	/// passa por aqui, entao o prazo da forma continua correndo e a fera cai sozinha. O que congela e a
	/// DECISAO (pra quem?), nao o relogio.
	/// ================================================================================================
	/// </summary>
	private bool MenteDormindo(ServerPlayer npc)
	{
		if (npc.Papel == null || npc.DonoDoClone != 0) return false;
		if (_zonasComGente.Contains(npc.Zone.Hash)) return false;
		if (PresaImpostaPeloRoteiro(npc) != null) return false;

		npc.Moving = false;
		return true;
	}

	/// <summary>
	/// ============================ QUANTAS VEZES UM CORPO PENSOU DESDE O BOOT ============================
	/// Um `++` por corpo que ATRAVESSOU o <see cref="MenteDormindo"/>, e ele existe porque a pergunta
	/// do dono -- *"a mente so funciona quando tem jogador no planeta"* -- **nao e uma pergunta de
	/// tempo**. Medir microssegundos responde "quanto custa"; nao responde "rodou ou nao rodou".
	///
	/// E a diferenca nao e retorica, e o modo de falhar mais provavel deste sistema: uma mente que
	/// pensa **de vez em quando** (o "grande intervalo" que o dono deixou em aberto) mede quase o
	/// mesmo tempo de uma mente DESLIGADA, e mede exatamente o mesmo deslocamento -- um corpo que
	/// decide 1 vez em 900 tiques anda menos de um pixel, e a bancada que olha posicao diz "nao
	/// andou". Com o contador, "zero decisoes em 900 tiques" e uma afirmacao que **900 vezes zero**
	/// nao consegue imitar.
	///
	/// **CUSTO**: um incremento de campo por corpo ACORDADO por tique -- os congelados nem chegam
	/// aqui. Nao ha alocacao, nao ha consulta e o numero nao e lido em jogo; e o unico instrumento
	/// que responde a pergunta do dono na moeda em que ela foi feita.
	/// ================================================================================================
	/// </summary>
	private long _decisoesDaMente;

	/// <summary>UM corpo dirigido, um tique. Separado pra o `try` poder ser POR CORPO.</summary>
	private void TicarUmCorpo(ServerPlayer npc, double dt, double dtDaMente)
	{
		// --- 0. SEM PLATEIA, SEM MENTE -------------------------------------------
		// O congelamento anti-lag saiu de dentro do ramo do habitante e subiu pra ca. Ver
		// <see cref="MenteDormindo"/>: la esta a prova de que subir NAO muda o resultado, e aqui
		// esta o que se ganha com isso -- um corpo congelado deixou de pagar tres coisas que ele
		// pagava caladamente todo tique, a 30 Hz, so pra descobrir que nao havia ninguem:
		//
		//   * o REFLEXO do contra-feixe (quatro consultas de dicionario por corpo, abaixo);
		//   * a busca de presa (`PresaDoHostil` VARRE A LISTA DA ZONA INTEIRA -- 40 corpos em Vegeta
		//     eram 40 iteracoes por chefe por tique, num planeta sem ninguem);
		//   * o passo e a decisao, que ja estavam cortados.
		//
		// Sem esta guarda o reflexo era um absurdo escrito: um feixe so nasce de quem age, e numa
		// zona congelada NINGUEM age -- procurar raio inimigo ali e procurar o que nao pode existir.
		if (MenteDormindo(npc)) return;

		// (2026-11-05, o pedido 230) O TEMPO PARADO DO GULDO: no planeta dele o NPC nao pensa nem anda, e quem parou o tempo tem o ramo dele --
		// ver `GameServer.TempoParado.cs`
		if (TempoParadoPara(npc)) { LargarOInput(npc); return; }
		if (TicarQuemParaOTempo(npc, dt)) return;
		// (2026-11-13, o pedido 232h) O BABIDI nao decide nada: ele segue o Fat Boo -- ver `GameServer.Babidi.cs`
		if (SeguindoOBoo(npc, dt)) return;
		if (SeguindoGuia412(npc, dt)) return;

		// DAQUI PRA BAIXO E DECISAO, e o contador marca a fronteira. Ver <see cref="_decisoesDaMente"/>:
		// ele e o unico instrumento que separa "desligada" de "chamada de vez em quando", que sao as
		// duas opcoes que o dono deixou em aberto e que o relogio NAO distingue.
		_decisoesDaMente++;
		npc.TiquesDaMente++;

		// --- 0,5. O REFLEXO: TEM RAIO VINDO? -------------------------------------
		// Antes de qualquer decisao, e de proposito. Um feixe chegando nao e uma opcao tatica -- e
		// uma coisa que vai acertar em menos de um segundo, e o DM tratou isso FORA da arvore de
		// decisao, com recarga propria (`NPCAI.dm:374`). Ver `TickDoContraFeixe`.
		// (2026-12-17, o pedido 421) O Yakon gira e suga. Tambem nao rebate raios por reflexo.
		bool yakon421 = npc.Papel?.Molde.Id == "yakon";
		if (!yakon421 && (!_rondas452.TryGetValue(npc.Id, out var agente452) || !(agente452.Posto.Guarda || agente452.Posto.Nave)))
			TickDoContraFeixe(npc, NowMs());

		// --- 1. DE QUEM E ESTE CORPO, E ATRAS DE QUEM ELE VAI ---------------------
		ServerPlayer? presa;
		Vec2 destino;

		if (npc.DonoDoClone != 0)
		{
			// ============================ O CORPO QUE A MENTE ERGUEU ============================
			// Sao QUATRO hoje -- o reflexo, o habitante, o jogador lembrado e o chefe convocado (a lista
			// do pedido 124c, `GameServer.MenteLista.cs`) -- e eles compartilham este ramo de proposito:
			// todos vem atras do dono, somem com ele, e cair ou morrer e a VITORIA dele (ate 2026-10-27
			// eles se REERGUIAM, o `clone_watch` do DM). O que difere e a FICHA (o reflexo copia a sua; o
			// chefe tem a ficha pronta dele, com degraus e roteiro), e ficha nao e comportamento.
			// ================================================================================
			if (!_players.TryGetValue(npc.DonoDoClone, out ServerPlayer? dono)
				|| dono.Zone.Hash != npc.Zone.Hash)
			{
				RemoverNpc(npc);   // o dono sumiu: nao ha por que este corpo existir
				return;
			}

			// (2026-10-27, o pedido 124c) O DONO CAIU COM A LEMBRANCA DE PE: DERROTA -- ele acorda, e o foco abalado nao mergulha por um
			// tempo. Em jogo a borda do corpo largado o tira antes deste tique (a marca vem no `SairDaMente`); aqui chega quem nao tem corpo
			// largado. Ver `GameServer.MenteLista.cs`.
			if (dono.Ficha.KO && !npc.Ficha.KO && !npc.Ficha.dead)
			{
				PerderNaMente(dono);
				return;
			}

			if (npc.Ficha.dead)
			{
				// ============================ (2026-10-27, o pedido 124c) MORRER E VITORIA, COMO O NOCAUTE ============================
				// Ate o pedido 124c as duas quedas eram opostas de proposito: o nocaute se reerguia (o `clone_watch` do DM, o parceiro de
				// treino infinito) e so a MORTE encerrava o transe, com a onda da volta. O dono trocou a regra -- *"Vitoria e escolhe outro"*:
				// as duas quedas pagam o BP pela forca da lembranca e devolvem a lista (`VencerNaMente`, que tambem a desfaz nesta linha --
				// senao este mesmo ramo a reencontraria morta no tique seguinte). O transe so acaba pela porta (acordar sem luta) ou pela
				// derrota.
				// ========================================================================================================================
				VencerNaMente(dono, npc);
				return;
			}

			if (npc.Ficha.KO)
			{
				// CAIDO, NAO AGE -- a mesma guarda dos outros dois ramos, e pelo mesmo motivo: sem ela o
				// `Atacar` seria chamado a 30 Hz contra o `PodeAtacar()` de um corpo no chao.
				npc.Moving = false;
				// (2026-10-27, o pedido 124c) DERRUBAR A LEMBRANCA E VITORIA -- o dono: "Vitoria e escolhe outro". Ela nao se reergue mais (o
				// `clone_watch` do DM saiu inteiro): paga o BP pela forca dela e devolve a lista.
				VencerNaMente(dono, npc);
				return;
			}

			// ============================ O BP DO REFLEXO NAO ANDA SOZINHO ============================
			// O `NPCTicker()` do `MindClone` (`MindMeditate.dm:322-327`) inteiro, e ele e a mesma forma
			// (e a mesma tolerancia) do pino de chefe do `TickDoRoteiro`: o corpo passa pelos mesmos
			// lacos de ficha de um jogador, entao **lutar rende BP pra ele tambem**
			// (`Fighter.FightGain`). Sem esta reescrita, um treino longo deixaria um reflexo mais forte
			// do que o dono que o gerou -- crescendo por combate, com o dono limitado a um quarto do
			// ganho la dentro. Ver <see cref="ServerPlayer.BpDaMente"/>.
			//
			// A LEMBRANCA DE CHEFE NAO PASSA POR AQUI (`BpDaMente` zero): o pino dela e o
			// `Papel.BpsPinados`, reancorado pelo `TickDoRoteiro`. Um segundo pino sobre o mesmo numero
			// seria duas contas discordando no meio da luta.
			// ======================================================================================
			if (npc.BpDaMente > 0 && Math.Abs(npc.Ficha.BP - npc.BpDaMente) > 0.5)
			{
				npc.Ficha.BP = npc.BpDaMente;
				npc.Ficha.Statify();
				npc.Ficha.PowerLevel();
				npc.SigAtributos = "";
			}

			// (2026-12-17, o pedido 421) A repeticao mantem a mesma luta da nave, sem perseguir nem saltar ate o dono.
			if (yakon421) { TicarDreno421(npc, NowMs()); return; }

			// ============================ SEM PAREDE, A COLEIRA ============================
			// A mente perdeu a borda a pedido do dono, e a parede fazia uma coisa que ninguem tinha
			// escrito: ela devolvia quem fugia. Este ramo persegue sem raio e sem desistencia (duas
			// linhas abaixo), mas o reflexo copia a SUA ficha e portanto a sua velocidade -- ele nunca
			// alcanca quem foge em linha reta. Num quarto isso nao aparecia; num plano sem fim, o
			// combate mental deixaria de fechar por vitoria. Ver `DimensaoMental.RaioDaColeira` pro
			// argumento inteiro (e pro porque de reaparecer em vez de acelerar).
			//
			// VALE PRO CHEFE CONVOCADO TAMBEM, e de proposito: ele divide este ramo justamente porque
			// as duas coisas que a mente ergue tem o mesmo desenho -- vem atras de voce e somem com
			// voce. Fugir de um Freeza de lembranca ate a linha do horizonte nao e menos quebrado.
			// ============================================================================
			if (DimensaoMental.FugiuDoDono(npc.Pos, dono.Pos)) ReaparecerNaFrente(npc, dono);

			presa = PresaDoReplay417(npc, dono);
			destino = presa.Pos;
		}
		else if (_splitformsG12.TryGetValue(npc.Id, out SplitformG12? copiaDividida))
		{
			// A COPIA DO SPLIT FORM (lote G12): quem manda nela e a ORDEM do dono, por verbo -- nem molde,
			// nem fera. Ver `GuiarSplitformG12`.
			if (!GuiarSplitformG12(npc, copiaDividida, out presa, out destino)) return;
		}
		else if (_simulacoes.TryGetValue(npc.Id, out int donoDaSimulacao))
		{
			// (v0.2.1) A SIMULACAO DO SIMULADOR: caca quem a pediu, e se desfaz quando um dos dois cai -- nem molde,
			// nem fera. Ver `GuiarASimulacao` (`GameServer.MaquinasGrandes.cs`).
			if (!GuiarASimulacao(npc, donoDaSimulacao, out presa, out destino)) return;
		}
		else if (_espiritosDoCargo.TryGetValue(npc.Id, out ProvaEmCurso? provaDoCargo))
		{
			// (2026-10-19) O ESPIRITO DO CARGO: caca quem o invocou, e so ele -- nem molde, nem fera. Ver `GuiarOEspirito`
			// (`GameServer.ProvaDoCargo.cs`).
			if (!GuiarOEspirito(npc, provaDoCargo, out presa, out destino)) return;
		}
		else if (_companheiros.TryGetValue(npc.Id, out CompanheiroSolto? criaturaSolta))
		{
			// (v0.2.1) A CRIATURA DE UMA CAPSULA DE COMPANHEIRO: segue o dono e persegue quem ele manda -- nem molde, nem
			// fera. Ver `GuiarOCompanheiro` (`GameServer.Companheiros.cs`).
			if (!GuiarOCompanheiro(npc, criaturaSolta, out presa, out destino)) return;
		}
		else if (_treinosDeAmizade.TryGetValue(npc.Id, out TreinoDeAmizade? treinoDeAmizade))
		{
			// (2026-10-21) O HABITANTE NUM TREINO DE AMIZADE COM UM JOGADOR: a presa e o parceiro, e o cerebro sabe que e treino -- ANTES do
			// ramo do habitante, que lhe tiraria o `LutaDeTreino` ao ver uma presa. Ver `GuiarOTreinoDeAmizade` (`GameServer.Amizade.cs`).
			if (!GuiarOTreinoDeAmizade(npc, treinoDeAmizade, out presa, out destino)) return;
		}
		else if (_corposDosRivais.TryGetValue(npc.Id, out CorpoDeRival? rivalEmServico) && RivalEmServico(rivalEmServico))
		{
			// (2026-12-12, o pedido 366) O RIVAL EM SERVICO -- seguindo o dono, ou numa ajuda: a presa e o alvo da ajuda, e o rumo e o dono.
			// DEPOIS do treino de amizade (a luta de rival manda) e ANTES do ramo do habitante, que o devolveria a rotina. Ver `GuiarORival`
			// (`GameServer.Rival.cs`).
			if (!GuiarORival(npc, rivalEmServico, out presa, out destino)) return;
		}
		else if (_droides.TryGetValue(npc.Id, out Droide? droideDoComputador))
		{
			// (v0.2.1) O DROIDE DO SUPER COMPUTADOR: segue o dono e ataca quem ele manda -- nem molde, nem fera. Ver
			// `GuiarODroide` (`GameServer.SuperComputador.cs`).
			if (!GuiarODroide(npc, droideDoComputador, out presa, out destino)) return;
		}
		else if (_outrasMetades.TryGetValue(npc.Id, out OutraMetade? metade))
		{
			// (2026-10-16) A OUTRA METADE DE UM CORRUPTED MAJIN: a presa e o mestre, e so ele -- nem molde, nem fera. Ver
			// `GuiarAOutraMetade` (`GameServer.SagaDoMajin.cs`).
			if (!GuiarAOutraMetade(npc, metade, out presa, out destino)) return;
		}
		else if (npc.PresoGuardado != 0)
		{
			// A IMAGEM DE UM MAJIN, dentro dele: a presa e o prisioneiro que ela guarda, e so ele -- nem
			// molde, nem fera. Ver `GuiarOGuardiaoDoMajin` (`GameServer.AbsorcaoMajin.cs`).
			if (!GuiarOGuardiaoDoMajin(npc, out presa, out destino)) return;
		}
		else if (_rondas452.TryGetValue(npc.Id, out Ronda452? ronda))
		{
			// (2026-12-19, o pedido 452) Patrulha a vizinhanca. O soldado comum atacaria os moradores.
			if (!GuiarRonda452(npc, ronda, out presa, out destino)) return;
		}
		else if (_patrulheiroDe.ContainsKey(npc.Id))
		{
			// (2026-10-31, o pedido 198) O PATRULHEIRO DA PATRULHA GALACTICA (e o Bills que ela chama): a presa e o procurado que ele veio
			// prender, e so ele -- nem molde, nem soldado. ANTES do ramo do soldado de proposito: aquele cacaria o povo do planeta. Ver
			// `GuiarOPatrulheiro` (`GameServer.PatrulhaGalactica.cs`).
			if (!GuiarOPatrulheiro(npc, out presa, out destino)) return;
		}
		else if (npc.Papel is { Tipo: Jandirus.Core.Npc.TipoDeNpc.Animal } && npc.CerebroDaPosse == null)
		{
			// O BICHO (2026-10-10): nem habitante, nem hostil de saga. O manso pasta em volta da toca e corre de
			// quem bate; o bravo morde o jogador que entra no faro, ate a borda do territorio; e quem cai, morre.
			// ANTES do ramo do habitante de proposito: aquele entregaria o bicho ao `PresaDoHostil` (vinte tiles
			// de faro, sessenta de perseguicao -- a regra de chefe) e ao passeio sem toca da `Rotina`. Ver
			// `GuiarOAnimal` (`GameServer.Animais.cs`).
			if (!GuiarOAnimal(npc, dt, out presa, out destino)) return;
		}
		else if (npc.Papel is { Tipo: Jandirus.Core.Npc.TipoDeNpc.Soldado } && npc.CerebroDaPosse == null && !SoldadoComoHostilComumDeTeste)
		{
			// (2026-10-18) O SOLDADO DE SAGA (a tropa do Freeza em Namek): nem habitante, nem hostil comum. Ele caca o POVO do planeta -- NPC
			// inclusive: o "AI nao ataca AI" do DM e a regra do hostil, e a tropa existe justamente pra atacar o povo --, vai atras das esferas do
			// chao e de quem as carrega, revida quem o ataca e foge quando e derrotado. ANTES do ramo do habitante de proposito: aquele o
			// entregaria ao `PresaDoHostil`, que so ve jogador. Ver `GuiarOSoldado` (`GameServer.TropaDaSaga.cs`).
			if (!GuiarOSoldado(npc, out presa, out destino)) return;
		}
		else if (_observadoresDaSaga.Count > 0 && npc.CerebroDaPosse == null && ObservandoOParceiro(npc, dt))
		{
			// (2026-11-01, o pedido 210) O CHEFE QUE OBSERVA -- o Vegeta da saga Saiyajin: enquanto o Nappa esta de pe ele nao luta, so fica perto
			// dele olhando (o dono: *"Vegeta n luta e fica so observando o nappa lutar"*). ANTES do ramo do habitante de proposito: aquele o
			// entregaria ao `PresaDoNpc`, que caca o planeta inteiro. Quem o move e o `ObservandoOParceiro` (`GameServer.SagaSaiyajin.cs`).
			return;
		}
		else if (npc.Papel != null && npc.CerebroDaPosse == null)
		{
			// ============================ O HABITANTE. ELE NAO E A FERA. ============================
			//
			// ============================ E O `CerebroDaPosse == null` E O QUE O MANTEM SENDO HABITANTE ============================
			// Sem ele, um NPC possuido (o Saiyajin que a lua cheia pegou) cairia AQUI e cacaria com as
			// regras do molde dele: um cidadao Saiyajin virado macaco de dez metros ficaria *"peaceful
			// until hit"*, passeando um tile a cada 20 segundos. O pedido do dono e o oposto -- a fera
			// *"sai batendo em qualquer coisa"* --, e quem faz isso e o ramo de baixo.
			//
			// Repare que a pergunta e a POSSE e nao o Oozaru: quem decide que este corpo virou fera e o
			// `TickDoOozaru`, e um segundo `if (Oozaru != Nao)` aqui seria a mesma regra escrita num
			// lugar que nao a conhece -- e o que ficaria velho no dia da terceira possessao.
			// ==============================================================================================================
			// Este ramo nasceu com o povoamento e ele existe por uma razao so: `PresaDaFera` devolve
			// *o corpo em pe mais proximo, seja quem for*. Um cidadao com esse alvo sai socando o
			// primeiro jogador que pousar no planeta -- e o `mob/npc/Citizen` do DM e o oposto disso
			// (`AIAlwaysActive = 0`, *"peaceful until hit"*).
			// ==================================================================================

			// MORTO SAI DO MUNDO, e nao renasce (ver o `TickCombate`). Aqui so se para de dirigir:
			// quem o remove e o laco de combate, no proximo tique, com a lista ja materializada.
			// O TORNEIO SEGURA quem espera a vez (o `apply_hold` do DM): imovel ate ser chamado. E o lutador da vez fica parado ate o
			// "COMECEM!" (o `tourney_lock`: sem oponente designado, nada de vida diaria, de spar nem de passeio pra fora da arena).
			if (ForaDaVezNoTorneio(npc)) { npc.Moving = false; return; }
			// Morto DE PE (o lutador do Outro Mundo) continua vivo pra IA; o cadaver deitado, nao.
			if (npc.Ficha.dead && !npc.MortoDePe) { npc.Moving = false; return; }

			// CAIDO, PARA. Mesma guarda do corpo possuido, e pelo mesmo motivo: sem ela o `Atacar`
			// seria chamado a 30 Hz contra o `PodeAtacar()` de um corpo no chao.
			if (npc.Ficha.KO) { npc.Moving = false; return; }

			// O CONGELAMENTO ANTI-LAG NAO MORA MAIS AQUI -- ele subiu pro passo 0 (`MenteDormindo`),
			// porque nesta altura o custo que ele existe pra evitar JA FOI PAGO: `PresaDoNpc` de um
			// chefe e uma varredura da zona inteira.
			// (2026-12-17, o pedido 421) O Yakon fica onde esta e drena o Ki de quem se aproxima.
			if (yakon421) { TicarDreno421(npc, NowMs()); return; }
			presa = PresaDoNpc(npc);

			// ============================ HABITANTE TEM VIDA DIARIA ============================
			// Sem presa, quem dirige o corpo e a `Rotina` (ocio, passeio, treino, conversa, convite,
			// spar, descanso -- ver `GameServer.Rotina.cs`). Ela substituiu o passeio antigo, que era
			// o `idle_wander_loop` do original (PlanetPopulation.dm:122-131): um passo de um tile a
			// cada 4,5-9,5 s. O passeio dela e o herdeiro desse passo -- e nao o `RumoDaFera`, que
			// ja espalhou um vilarejo inteiro pelo mapa uma vez (75 tiles em 20 s, medidos).
			//
			// Com presa (um jogador provocou), a vida diaria para na hora e o cerebro de combate
			// assume, como sempre. A rotina devolve TRUE so no spar -- ai a presa e o parceiro e o
			// cerebro luta com o golpe nao-letal de todo NPC. Nos outros afazeres ela ja moveu (ou
			// parou) o corpo neste tique, e nao ha mais o que pensar.
			// ==================================================================================
			if (presa != null)
			{
				if (npc.Rotina is { Afazer: not Afazer.Ocioso } r) r.Interromper("presa de verdade");
				if (npc.Cerebro is { LutaDeTreino: true } deixouOTreino) deixouOTreino.LutaDeTreino = false;   // (v0.2.1) a briga agora e de verdade
				if (npc.Ficha.train) npc.Ficha.train = false;
				destino = presa.Pos;
			}
			// (2026-12-15, o pedido 391) A casa e a base sao destinos sem corpo para o cerebro da IA.
			else if (_cercosDosViloes.TryGetValue(npc, out var cerco)) destino = CaminharNoCerco(npc, cerco);
			else if (!TicarARotina(npc, dtDaMente, dt, out presa, out destino)) return;
		}
		else
		{
			// O CORPO POSSUIDO. Ele e de um jogador -- nao se remove, nao se mata: quando a
			// posse acaba, quem a armou tira o cerebro e o dono volta a dirigir.
			//
			// ============================ ESTE RAMO ERA "A FERA", E HOJE SAO DUAS ============================
			// O Oozaru sem controle (`TickDoOozaru`, passo 5) e a furia lendaria
			// (`TickDaFuriaLendaria`) caem os dois aqui, e de proposito: o comportamento que o DM
			// pede pros dois e o mesmo -- *"receita do rampage do Oozaru selvagem"*, palavra do
			// proprio `lssjbuff.dm:566`. O que difere entre elas mora no CEREBRO (temperos
			// diferentes) e no RELOGIO, nao aqui.
			// ==========================================================================================
			//
			// CAIDO, O CORPO PARA. Ele nao "morre" como o clone (o Oozaru sobrevive ao KO no DM
			// -- o que o KO tira e o ganho de maestria; e o `while` do berserk tem `!KO && !dead`);
			// ele so nao age. Sem esta guarda o `Atacar` seria chamado a 30 Hz contra o
			// `PodeAtacar()` de um corpo no chao.
			// (2026-12-08, pedido 318) MORTO, SO O CADAVER PARA: o fantasma de pe do Outro Mundo possuido (a furia lendaria, o Oozaru
			// selvagem, o Majin insano) e dirigido como o vivo. O dono: "quem ta morto nenhuma forma berserk funciona, a pessoa fica
			// parada" -- o `dead` cru daqui largava o fantasma sem a IA e sem o dono (que nao manda num corpo possuido). A posse so
			// desarma pelo cadaver (`EhCadaver`, nos tres tiques que a armam), e o ramo do habitante, acima, ja perguntava assim.
			if (EhCadaver(npc) || npc.Ficha.KO) { npc.Moving = false; return; }

			// "ele sai batendo em qualquer coisa e atacando tudo" (a fera) / "ataca TUDO que ve
			// (player OU NPC)" (a furia): qualquer corpo QUE ELE VE -- sem dono, sem faccao, sem alvo
			// marcado, inclusive outro possuido. O "ve" e o `oview` do DM, com o raio de cada um (5 tiles
			// o macaco, 10 a furia) e a parede no meio: ver `PresaDaFera`.
			// `soJogadores: false` -- e o unico lugar do port em que "seja quem for" e a regra, e ela e
			// literal: *"o corpo ataca TUDO que ve (player OU NPC)"* (`lssjbuff.dm:563`).
			//
			// O CRIVO DO `NPCAI.dm:439` ("AI nao ataca AI") NAO VALE AQUI, e agora isso vale pros dois
			// tipos de corpo que caem neste ramo. Antes a frase era "o corpo aqui e de um JOGADOR
			// possuido"; com o Oozaru dos NPCs ele tambem recebe um Saiyajin de povoamento -- e a
			// dispensa continua certa **pelo motivo e nao pela excecao**: aquele crivo existe pra
			// vilarejo nao se auto-exterminar, e um macaco de dez metros que perdeu a razao nao esta
			// escolhendo alvo por faccao. Se ele respeitasse o crivo, um Oozaru solto num planeta de
			// NPCs nao encostaria em ninguem ate um jogador pousar.
			presa = PresaDaFera(npc, soJogadores: false);
			destino = presa?.Pos ?? RumoDaFera(npc);
		}

		// --- 2. O QUE O JOGO RESPONDE QUE ELE PODE (1 Hz) -------------------------
		// A leitura varre o catalogo de formas; pagar isso 30 vezes por segundo por corpo seria o
		// custo da IA crescendo com o numero de bichos sem nada em troca. Nada aqui muda em 33 ms.
		Cerebro cerebro = npc.Cerebro!;
		// O PERFIL CORTA POR CIMA das capacidades: o que o corpo sabe e nao usa (voo, ki). Ver
		// `Core/Ai/PerfilDeCombate.cs` -- ele so desliga, nunca da o que o funil do jogador negou.
		if (cerebro.PrecisaLerCapacidades(dtDaMente)) cerebro.Poderes = npc.Perfil.Filtrar(LerCapacidades(npc));

		// --- 3. A DECISAO E A EXECUCAO, IDENTICAS PROS DOIS -----------------------
		// O RELATO E LIGADO AQUI E NAO NO NASCIMENTO DO CEREBRO, e a diferenca importa: sao varios
		// lugares que criam cerebro (o molde, o reflexo, a fera, a furia, a copia do Split Form -- a lista
		// argumentada e a secao (d) da `--iateste`) e o proximo viria com a proxima posse.
		// Escrever todo tique e uma atribuicao de bool e nao ha onde esquecer.
		cerebro.Explicando = _diagIa;

		// A LINHA DE VISAO SO E TRACADA PRA QUEM TEM O QUE ATIRAR -- quem nao comprou nenhuma das tres
		// tecnicas que voam (ver `TecnicasDeLonge`) nao paga a varredura de segmento. Passar a
		// resposta do arsenal como argumento e o que mantem esse custo fora do caminho de 30 Hz de
		// todo mundo, em vez de perguntar la dentro.
		// (v0.2.1) ...e pra quem tem INVESTIDA: a corrida contra a parede erra caro -- `Capacidades.PedeLinha`.
		Percepcao p = LerPercepcao(npc, presa, destino, cerebro.Poderes.PedeLinha);
		Plano antes = cerebro.Atual;
		Comando c = cerebro.Pensar(p, dtDaMente, _rng);
		// (2026-10-25) CHAMOU O ALVO DE COVARDE (a frase da arena): o alvo fica marcado, e se ele tambem for IA volta pra linha e luta no
		// chao. Ver `MarcarComoCovarde` (`GameServer.Torneio.cs`).
		if (c.ChamouDeCovarde && presa != null) MarcarComoCovarde(presa);
		// (O bicho bravo fecha a distancia CORRENDO: ele nao tem a investida do golpe. Ver `PassoDeBicho`.)
		if (EhAnimal(npc)) c = PassoDeBicho(c);
		AplicarComando(npc, c, dt);

		// A PISCADA: quem sabe a Afterimage e esta fechando a distancia some e reaparece nas costas da presa. Pela
		// porta do jogador (`Zanzoken`), com recarga propria. Ver `GameServer.PiscadaDaIa.cs`.
		if (presa != null) PiscarPelaIa(npc, presa, cerebro.Atual);

		// ============================ A DECISAO VIRA DADO ============================
		// So na TROCA de plano: um despejo por tique seriam 30 linhas por segundo por corpo, e o
		// console viraria inutil exatamente quando fosse mais preciso.
		//
		// Isto existe pro risco que este desenho ja sabe que vai correr: a calibragem come mais
		// tempo que o codigo, e calibrar sem ver POR QUE ele decidiu e tentativa e erro no escuro.
		// ==========================================================================
		if (_diagIa && cerebro.Atual != antes)
			GD.Print($"[ia] {npc.Name}: {antes} -> {cerebro.Atual}  ({cerebro.Porque})"
				   + $" | vida {p.VidaFrac:0.00} ki {p.KiFrac:0.00} dist {p.Distancia:0} "
				   + $"andares {p.MeuAndar}/{p.AndarDoAlvo}"
				   // AS EMOCOES VAO JUNTO porque sao o que explica duas decisoes DIFERENTES com os
				   // mesmos numeros de vida e distancia. Sem elas no despejo, calibrar o
				   // `behavior_check` seria adivinhar -- e o proprio cabecalho do `--diagia` diz que a
				   // calibragem come mais tempo que o codigo.
				   + $" | furia {cerebro.FuriaExpressa:0.00} cautela {cerebro.CautelaExpressa:0.00}");
	}

	/// <summary>
	/// FALA COM TODO MUNDO QUE ESTA NAQUELE BOLSO -- o `for(var/mob/P in members)` do original, que
	/// aqui e a lista da zona (a mente NAO tem lista de membros: ver o cabecalho de
	/// `GameServer.Mente.cs`).
	/// </summary>
	private void AvisarNaMente(ZoneKey mente, string frase)
	{
		foreach (ServerPlayer o in ZoneList(mente.Hash))
			if (o.Peer != null) Avisar(o, frase);
	}

	/// <summary>
	/// ATRAS DE QUEM ESTE NPC VAI -- e a resposta depende do que ele E, nao de onde ele esta.
	///
	/// ============================ PACIFICO ATE APANHAR ============================
	/// O cidadao nao procura ninguem: ele so conhece **quem bateu nele**, e so enquanto o rancor
	/// durar. E o `provoke()` do original (PlanetPopulation.dm:106-120), disparado pelo
	/// `refresh_combat_tag()` -- que os procs de melee e de rajada chamam na vitima ANTES de
	/// resolver o golpe, *"so this fires no matter the outcome"*: um NPC muito mais forte que
	/// esquiva de tudo ainda assim se vira e luta.
	///
	/// O prazo e o `combat_tag_duration` (90 s, UpdateFightingList.dm:8). Ele e o que transforma
	/// "apanhei" -- que e um EVENTO -- num estado que dura: sem prazo, o cidadao revidaria no tique
	/// do golpe e esqueceria no seguinte.
	/// ==========================================================================
	///
	/// ============================ E ISTO APAGA O TERMO QUADRATICO DO CIDADAO ============================
	/// `PresaDaFera` varre a lista da zona inteira, por corpo, todo tique -- O(n^2) por zona (medido
	/// no mapeamento: 1000 corpos numa zona = 1,0 ms/tique so nisso). O cidadao **nao varre nada**:
	/// um `TryGetValue` por id. Nao foi otimizacao, foi consequencia de portar a regra certa -- e e
	/// por isso que o teto de lotacao desta camada e o snapshot e nao a IA.
	///
	/// A varredura larga so acontece quando o rancor esta vivo e o agressor sumiu (mudou de zona,
	/// morreu, deslogou): e o `for(var/mob/P in oview(12,src))` do `provoke()`, que existe pelo mesmo
	/// motivo la (*"ki kills / stale lastDamager -> widen the search"*).
	/// ==============================================================================================
	/// </summary>
	/// <summary>
	/// ============================ O ALVO IMPOSTO PELO ROTEIRO ============================
	/// E o `bev_prey` do original (BossEvents.dm:264), e o comentario de la e a regra inteira:
	/// *"absorcao e prioridade ABSOLUTA: larga a luta atual"*. O Cell atras de um androide
	/// NOCAUTEADO e o caso que existe hoje -- e ele **so** existe porque este ramo nao filtra por
	/// KO: a caca normal pula quem esta no chao (e tem que pular, senao a fera fica parada em cima
	/// de um corpo caido ate o prazo vencer), entao sem este canal o Cell nunca chegaria perto.
	///
	/// Morto ou fora da zona, o alvo imposto cai sozinho -- nao ha campo pra limpar aqui, e quem
	/// escreve o id (`AbsorverCompanheiroCaido`) reescreve zero na mesma volta em que a presa some.
	///
	/// **SEPARADO DO `PresaDoNpc` PORQUE ELE E A UNICA PRESA QUE NAO PRECISA DE JOGADOR**, e por
	/// isso e ele -- e so ele -- que o congelamento tem que perguntar antes de mandar o corpo dormir.
	/// Ver <see cref="MenteDormindo"/>. Continua sendo a PRIMEIRA pergunta do funil de presa: quem
	/// chama `PresaDoNpc` recebe a mesma resposta de antes, na mesma ordem.
	/// ================================================================================
	/// </summary>
	private ServerPlayer? PresaImpostaPeloRoteiro(ServerPlayer npc) =>
		npc.Papel is { PresaDoRoteiro: not 0 }
		&& _players.TryGetValue(npc.Papel.PresaDoRoteiro, out ServerPlayer? imposta)
		&& (!imposta.Ficha.dead || imposta.MortoDePe)   // o morto DE PE do Outro Mundo e presa valida (torneio celeste)
		&& imposta.Zone.Hash == npc.Zone.Hash
			? imposta : null;

	/// <summary>
	/// (2026-10-16) ESTE CORPO E UM MORTO NO CHAO -- o cadaver, e nao o morto de pe do alem (`EhCadaver`). E a pergunta que o rancor
	/// do habitante e o saque faziam com o `dead` cru: no alem todo mundo esta morto, e a alma nao revidava nem se revistava.
	/// </summary>
	private static bool MortoCaido(ServerPlayer o) => MortoDePeComoCadaverDeTeste ? o.Ficha.dead : EhCadaver(o);

	/// <summary>DEFEITO INJETADO (`--infernoteste`): o morto de pe volta a contar como cadaver no rancor e no saque -- o `dead` cru de antes.</summary>
	internal static bool MortoDePeComoCadaverDeTeste;

	private ServerPlayer? PresaDoNpc(ServerPlayer npc)
	{
		// O ALVO IMPOSTO PELO ROTEIRO VEM ANTES DE TUDO -- ver `PresaImpostaPeloRoteiro`.
		if (PresaImpostaPeloRoteiro(npc) is { } imposta) return imposta;

		// HOSTIL (chefe de saga; e o inimigo comum no dia em que voltar): **so em jogador** -- o
		// `AI nao ataca AI` do `NPCAI.dm:439` -- e agora DENTRO DE UM RAIO. Ver `PresaDoHostil`.
		// (2026-11-01, o pedido 218) ...MENOS O FAT BOO DA SAGA, que e NEUTRO: so revida quem bate nele, como o habitante (o rancor logo
		// abaixo) -- *"ele vai ser um npc neutro, ele vai andar pelo planeta terra e so ataca quem o atacar"*. Ver `GameServer.SagaDoBuu.cs`.
		if (npc.Papel is not { Pacifico: true } && !BooNeutro(npc)) return PresaDoHostil(npc);

		// O RANCOR VENCEU: ele volta a ser um habitante. Nao ha campo pra limpar -- o prazo E o
		// estado, e um `AlvoDoNpc = 0` a mais seria uma segunda verdade sobre a mesma coisa.
		if (NowMs() >= npc.RancorAte) return null;

		// O AGRESSOR TEM QUE SER GENTE, nos DOIS ramos -- e literal: o `provoke()` do DM exige
		// `atk.client` tanto no `lastDamager` quanto na busca alargada (`PlanetPopulation.dm:113-118`).
		// Sem isto, um chefe de saga que encostasse num cidadao punha o vilarejo pra revidar NELE, e
		// esse revide marcava a saga como "engajada" (ver `MonitorarChefe`) -- o ultimato de destruicao
		// do planeta encurtando por uma briga entre dois robos.
		// (2026-10-16) O MORTO DE PE E PRESA -- so o cadaver fica de fora. O dono: *"npcs mortos n estao lutando mesmo q eu bata
		// neles"*. Era o `dead` cru: no alem TODO jogador esta morto, e a alma (e o habitante vivo do Ceu e do Inferno) nunca tinha
		// em quem revidar. E a regra do "morto luta como vivo" (v0.3.2), a mesma do `PresaDoHostil`.
		if (_players.TryGetValue(npc.UltimoAgressor, out ServerPlayer? quem)
			&& quem.Id != npc.Id && EhJogador(quem) && quem.Zone.Hash == npc.Zone.Hash
			&& !MortoCaido(quem) && !quem.Ficha.KO)
			return quem;

		// O AGRESSOR SUMIU e o rancor ainda vale: procura outro por perto. O raio e o `oview(12)` do
		// `provoke()` -- 12 tiles --, e o corte por raio e o que impede isto de virar a varredura da
		// fera com outro nome: quem esta do outro lado do mapa nao entra na conta.
		ServerPlayer? melhor = null;
		float perto = RaioDeProvocacao * RaioDeProvocacao;
		foreach (ServerPlayer o in ZoneList(npc.Zone.Hash))
		{
			// SO GENTE DE VERDADE. O `provoke()` do DM exige `P.client` em toda a busca alargada, e a
			// razao aparece no jogo: sem isso, dois cidadaos que se esbarrassem numa briga passariam
			// a se cacar e o vilarejo inteiro viraria uma rinha depois do primeiro soco de um jogador.
			if (!EhJogador(o) || MortoCaido(o) || o.Ficha.KO) continue;
			float d2 = (o.Pos - npc.Pos).LengthSquared;
			if (d2 >= perto) continue;
			perto = d2; melhor = o;
		}
		return melhor;
	}

	/// <summary>
	/// O raio da busca alargada do <see cref="PresaDoNpc"/>. **LITERAL**: o `oview(12,src)` do
	/// `provoke()` (PlanetPopulation.dm:114), que o proprio autor alargou de 6 pra 12.
	/// </summary>
	private const float RaioDeProvocacao = 12 * Jandirus.Core.World.ZoneCollision.TileSize;

	/// <summary>
	/// A DISTANCIA EM QUE UM HOSTIL NOTA ALGUEM. **LITERAL**: `#define MAX_AGGRO_RANGE 20`
	/// (`1A Defines.dm:67`), o raio do `viewers()` que o passo do JOGADOR varre pra acordar NPC
	/// (`NPCAI.dm:48`) -- no DM quem aciona a agressao e quem chega perto, e nao o monstro.
	/// </summary>
	private const float RaioDeAgressao = 20 * Jandirus.Core.World.ZoneCollision.TileSize;

	/// <summary>
	/// ATE ONDE ELE PERSEGUE DEPOIS DE ENGAJAR. **LITERAL**: o `aggro_dist*2` do leash
	/// (`NPCAI.dm:442`) e do reengajamento do `lostTarget` (`:161`), com `aggro_dist = 30` (`:52`).
	/// </summary>
	private const float RaioDePerseguicao = 60 * Jandirus.Core.World.ZoneCollision.TileSize;

	/// <summary>
	/// (v0.3.0, item 5) O CHEFE DE SAGA CACA O PLANETA INTEIRO. O dono (2026-10-15): *"a IA dos boss (tipo freeza etc) esta
	/// bem ruim, as vezes eles ficam perdidos no que fazer, eles precisam ser mais inteligentes que IA de npc normal"*. O
	/// hostil comum nota quem passa a vinte tiles (`MAX_AGGRO_RANGE`) e larga a sessenta (o leash) -- e o Freeza de uma saga,
	/// que veio ao planeta pelos jogadores dele, ficava parado do outro lado do mapa esperando alguem chegar perto. O chefe
	/// que a SAGA pos no mundo (`PapelDeNpc.DaSaga`) nota e persegue qualquer um na zona; o mesmo molde nascido fora de uma
	/// saga (admin, bancada, o Bills e o Whis na casa deles) continua com os raios do hostil comum.
	///
	/// DIVERGENCIA DECLARADA, e ela vai ALEM do DM: la o chefe de evento ja tinha um raio maior que o de todo NPC
	/// (`BEV_BOSS_AGGRO_DIST 40`, BossEvents.dm:28, com `AIAlwaysActive = 1` -- *"caca players a vista"*, :174), e o port
	/// dava a ele os 20/60 do hostil comum. Agora ele nao tem raio nenhum dentro do planeta dele.
	/// </summary>
	private static bool CacaOPlaneta(ServerPlayer npc) => !ChefeComRaioComumDeTeste && npc.Papel is { DaSaga: true };

	/// <summary>DEFEITO INJETADO (bancada `--diagv030`): o chefe de saga volta ao raio do hostil comum -- parado do outro lado do planeta.</summary>
	internal static bool ChefeComRaioComumDeTeste;

	/// <summary>
	/// ATRAS DE QUEM UM NPC HOSTIL VAI -- **dentro de um raio**, que e o que faltava.
	///
	/// ============================ O CHEFE CACAVA A ZONA INTEIRA, E NENHUM NPC DO DM FAZ ISSO ============================
	/// Ate aqui, todo corpo hostil pedia o `PresaDaFera`: *o corpo em pe mais proximo da zona*, sem
	/// distancia nenhuma. Numa zona de 1000 tiles isso e um chefe que sabe onde voce esta desde o
	/// instante em que voce pousa no planeta, e que atravessa o mapa atras de voce pra sempre. No DM
	/// o NPC nao procura: e o PASSO DO JOGADOR que o acorda, num raio de 20 tiles
	/// (`mob/OnStep -> viewers(MAX_AGGRO_RANGE)`, `NPCAI.dm:48`), e o `lostTarget` so re-procura
	/// dentro de `aggro_dist`.
	///
	/// ============================ E O RAIO DE LARGAR E MAIOR QUE O DE ADOTAR ============================
	/// Os dois numeros sao do original e a distancia entre eles E o comportamento: `aggro_dist*2`
	/// (60 tiles) pra largar, 20 pra adotar. O comentario do autor no leash diz por que a folga tem
	/// que ser grande -- *"a ZanzoClash/throw that displaces the NPC but keeps the target adjacent
	/// must NOT trip this"* --, e a distancia entre os dois numeros e o que impede o jogador de se
	/// soltar do chefe dando tres passos pra tras.
	///
	/// Sem os dois raios nao ha histerese, e sem histerese a briga PISCA: com um raio so, o corpo no
	/// limite entra e sai de "tem alvo" a cada passo, e o cerebro troca de plano junto.
	/// ==============================================================================================================
	///
	/// O CUSTO E O MESMO de antes: uma varredura da lista da zona, e ela agora tem uma SAIDA CURTA
	/// -- quem ja tem presa engajada e valida responde num `TryGetValue`, sem varrer nada. Numa saga
	/// em andamento (o caso comum) isso troca a varredura por uma consulta.
	///
	/// (v0.3.0) A EXCECAO E O CHEFE DE SAGA, por pedido do dono: ele volta a cacar a zona inteira -- ver
	/// `CacaOPlaneta`, logo acima. O hostil comum continua com os dois raios do DM.
	/// </summary>
	/// <summary>
	/// (2026-10-29) O RAIO EM QUE UM HOSTIL ACHA QUEM ESCONDE O PODER: 6 tiles -- o da vista de uma cena (o `view(src)` do DM). ESCOLHA minha: o
	/// dono pediu *"so de entrar dentro de um raio proximo deles"*, sem numero.
	/// </summary>
	private const float RaioDeQuemSeEsconde = 6 * Jandirus.Core.World.ZoneCollision.TileSize;

	/// <summary>
	/// (2026-10-29) ESTE HOSTIL ACHA <paramref name="o"/>? Quem nao esconde o poder, sempre (os raios do <see cref="PresaDoHostil"/> valem); quem
	/// esconde (relaxado ou escondido, `PoderEmUso.Escondido`) so dentro de <see cref="RaioDeQuemSeEsconde"/> E A VISTA, sem parede no meio
	/// (`LinhaDeVisaoLivre`, o mesmo amostrador do tiro). O pedido 152, o dono: *"npcs villoes e villoes de saga, ao vc relaxar/esconder o
	/// poder de luta, eles n conseguiriam te achar , so de entrar dentro de um raio proximo deles, mas se vc estiver atras de paredes ou mt
	/// longe com poder escondido, eles n te achariam automaticamente"*. Vale tambem pro chefe de saga, que caca o planeta inteiro.
	/// </summary>
	private bool AchaQuemSeEsconde(ServerPlayer npc, ServerPlayer o) =>
		EscondidoAchadoDeLongeDeTeste || !Jandirus.Core.Stats.PoderEmUso.Escondido(o.Ficha)
		|| ((o.Pos - npc.Pos).LengthSquared <= RaioDeQuemSeEsconde * RaioDeQuemSeEsconde && LinhaDeVisaoLivre(npc, o));

	/// <summary>(2026-10-29) DEFEITO INJETADO (`--iateste`): o hostil acha quem esconde o poder de longe -- o jogo de antes. Falso em jogo, sempre.</summary>
	internal static bool EscondidoAchadoDeLongeDeTeste;

	private ServerPlayer? PresaDoHostil(ServerPlayer npc)
	{
		// (2026-11-02) AS FOTOS DO ROBO `--diaginvasao`: o vilao solto deixa o fotografo de fora e vai so no povo (`SoltoSoCacaOPovoDeTeste`)
		if (SoltoSoCacaOPovoDeTeste && EhOCorpoDeUmSolto(npc))
		{
			ServerPlayer? doPovo = PovoPraOSolto(npc);
			npc.PresaEngajada = doPovo?.Id ?? 0;
			return doPovo;
		}

		// (2026-12-15, o pedido 391) Nem o jogador mais proximo nem a presa antiga furam a ordem do cerco.
		if (_cercosDosViloes.TryGetValue(npc, out var cerco) && !(SoltoNaoCacaOPovoDeTeste && EhOCorpoDeUmSolto(npc)))
			return PresaDoCerco(npc, cerco);

		// --- 1. A PRESA JA ENGAJADA, enquanto ela nao escapar do leash ------
		// As recusas sao as MESMAS da adocao (gente de verdade, viva, de pe, na mesma zona) -- e a
		// unica coisa que muda entre as duas pontas e o raio. Ver o `lostTarget` (`NPCAI.dm:161`).
		if (npc.PresaEngajada != 0
			&& _players.TryGetValue(npc.PresaEngajada, out ServerPlayer? engajada)
			&& engajada.Id != npc.Id && EhJogador(engajada)
			&& !EhCadaver(engajada)
			// (2026-10-18) QUEM MATA NAO LARGA O CAIDO -- o `if(src.target.KO && !src.murderToggle) lostTarget()` do DM (`NPCAI.dm:161`). O chefe de saga
			// (letal, `NascerChefeDaSaga`) fica com a presa nocauteada ate acabar com ela; o hostil comum a larga, como sempre.
			&& (!engajada.Ficha.KO || npc.Combate.Letal)
			&& engajada.Zone.Hash == npc.Zone.Hash
			&& (CacaOPlaneta(npc) || (engajada.Pos - npc.Pos).LengthSquared <= RaioDePerseguicao * RaioDePerseguicao)
			// (2026-10-29, o pedido 152) e quem esconde o poder so continua achado de perto e a vista -- ver `AchaQuemSeEsconde`
			&& AchaQuemSeEsconde(npc, engajada))
			return engajada;

		// --- 2. NOTAR ALGUEM: o corpo em pe mais proximo DENTRO do raio -----
		ServerPlayer? melhor = null;
		// (v0.3.0) O CHEFE DE SAGA NOTA QUEM ESTA NO PLANETA, e nao so quem passa a vinte tiles -- ver `CacaOPlaneta`.
		float perto = CacaOPlaneta(npc) ? float.MaxValue : RaioDeAgressao * RaioDeAgressao;
		foreach (ServerPlayer o in ZoneList(npc.Zone.Hash))
		{
			// (2026-10-16) O MORTO DE PE E PRESA -- so o cadaver fica de fora. E a regra do "morto luta como vivo" (v0.3.2) e da presa
			// imposta logo abaixo (`PresaImpostaPeloRoteiro`); com o `dead` cru, o vilao de saga que volta no Inferno (`GameServer.ViloesDoInferno`)
			// ignoraria justamente os mortos que foram la lutar com ele.
			if (o.Id == npc.Id || !EhJogador(o) || EhCadaver(o) || o.Ficha.KO) continue;
			// (2026-10-29, o pedido 152) QUEM ESCONDE O PODER (relaxado ou escondido) SO E NOTADO DE PERTO E A VISTA -- ver `AchaQuemSeEsconde`
			if (!AchaQuemSeEsconde(npc, o)) continue;
			float d2 = (o.Pos - npc.Pos).LengthSquared;
			if (d2 >= perto) continue;
			perto = d2; melhor = o;
		}

		// (2026-11-02, o pedido 227) O VILAO SOLTO SEM JOGADOR A VISTA CACA O POVO DO PLANETA (*"vai atacar os npcs nativos"*) -- o chefe da saga
		// continua so atras de gente. Ver `GameServer.ViloesInvasores.cs`.
		melhor ??= PovoPraOSolto(npc);

		// NAO HA CAMPO PRA LIMPAR NO CAMINHO DE VOLTA: escrever zero aqui e o proprio "esqueci".
		// Quem sumiu, morreu, caiu ou escapou do leash cai no ramo de cima e e reescrito na mesma
		// volta -- o campo nunca sobrevive a um alvo invalido por mais de um tique.
		npc.PresaEngajada = melhor?.Id ?? 0;
		return melhor;
	}

	/// <summary>
	/// QUEM A FERA VAI CACAR: o corpo em pe mais proximo QUE ELA VE.
	///
	/// Sem lista de inimigos e sem alvo marcado de proposito -- marcar alvo e uma decisao, e a
	/// fera nao decide nada. Caidos saem porque o `Cerebro` ja para de bater em quem esta no chao
	/// e um alvo caido so faria o macaco parar de pe em cima de um corpo ate o prazo vencer.
	/// (DIVERGENCIA DECLARADA: o macaco do DM so recusa `KO` na ADOCAO, `Oozaru.dm:191`; um alvo que cai
	/// depois continua `target` enquanto estiver a vista, `:196`.)
	///
	/// ============================ "VE" E O `oview` DO DM, E ELE TEM RAIO E PAREDE ============================
	/// Isto era *o corpo em pe mais proximo da ZONA* -- do outro lado do mapa e atraves de muro: um macaco
	/// solto na Terra sabia onde voce estava desde o pouso. As duas possessoes do DM escolhem por `oview`,
	/// e o `oview` e um quadrado de `get_dist` que a parede opaca corta:
	///
	///   * **O MACACO** (`Oozaru.dm:190-201`): `for(var/mob/M in oview(container))` pra ADOTAR, e
	///     `if(container.target in oview(container))` pra CONTINUAR -- saiu da vista, `target = null`.
	///     `oview(container)` sem numero e o `world.view`, e o `World.dm` nao o muda: o padrao do BYOND,
	///     **5 tiles** (o mesmo que a `RaioDaImitacaoG12` ja traduziu). <see cref="TilesDaVistaDoMacaco"/>.
	///   * **A FURIA** (`lssjbuff.dm:614-625`): `oview(LEGB_RANGE, src)` pra ADOTAR, com `LEGB_RANGE 10`
	///     (`:569`) e o crivo `!M.attackable` (o escudo da cena -- aqui o `Combate.Intocavel`); e ela
	///     **larga so pela distancia** (`get_dist(src, prey) > LEGB_RANGE`, `:614`) -- quem passa pra tras
	///     de um muro continua sendo a presa. <see cref="TilesDaFuria"/>.
	///
	/// A PRESA DE ANTES MORA NA <see cref="ServerPlayer.PresaEngajada"/>, que e o `target` do macaco e o
	/// `prey` da furia: sem memoria, o "larga so pela distancia" da furia viraria "larga ao passar atras de
	/// um muro", e um segundo corpo que chegasse mais perto roubaria a presa do macaco no meio da briga --
	/// o DM so troca de alvo quando o de agora sai da conta. E o mesmo campo do `PresaDoHostil`, com a
	/// mesma disciplina: revalidado inteiro a cada chamada e reescrito na mesma volta, entao nunca
	/// sobrevive a um alvo invalido. Quem o reescreve de fora e a Provocacao (`VirarAlvoDeG10`, o
	/// `M.target = usr` do `Taunt`) -- e agora a fera obedece a provocacao como no DM.
	///
	/// A PAREDE E A COLISAO, e isto e DIVERGENCIA DECLARADA: o servidor nao tem camada de OPACIDADE (a
	/// sombra e do cliente), entao "ve" e a <see cref="LinhaDeVisaoLivre"/> -- a mesma pergunta com que a
	/// IA decide se da pra atirar, que pula a parede de quem esta alto. No DM quase toda parede e densa E
	/// opaca; a vidraca que deixa ver sem passar e o que sobra de diferente.
	/// ==================================================================================================
	///
	/// ============================ "SEJA QUEM FOR" E VERDADE PRA UM DOS DOIS CHAMADORES ============================
	/// Esta funcao serve a duas coisas que o DM trata de maneira OPOSTA, e a diferenca nunca tinha
	/// sido escrita -- os dois usavam o mesmo laco sem crivo nenhum:
	///
	///   * **O CORPO POSSUIDO** (Oozaru selvagem, furia lendaria): qualquer corpo mesmo. E literal --
	///     *"o corpo ataca TUDO que ve (player OU NPC)"* (`lssjbuff.dm:563`). `soJogadores: false`.
	///   * **O NPC HOSTIL** (todo chefe de saga passa por aqui, via `PresaDoNpc`): **so jogador**. E
	///     literal tambem, e o comentario do autor e a regra inteira -- *"AI nao ataca AI -- EXCETO
	///     torneio e PRESA de evento (Cell vs androides)"* (`NPCAI.dm:439`); a busca de alvo do NPC
	///     corre a `player_list` com `M.client` (`:763-764`). `soJogadores: true`.
	///
	/// **A EXCECAO DO CELL NAO PRECISA SER ESCRITA AQUI**: o alvo imposto pelo roteiro (`bev_prey`) e
	/// respondido ANTES desta funcao, no topo do `PresaDoNpc` -- e por isso ele continua alcancando o
	/// androide nocauteado.
	///
	/// O QUE ISSO CUSTAVA, medido no `npcs.json`: os dois androides do elo do Cell nascem no MESMO
	/// tique (`diasMin/Max = 0`) na Earth, que tem 40 cidadaos planejados. Sem crivo eles cacavam um
	/// ao outro e a populacao -- 17 nocauteava 18, o Cell absorvia o caido (`AbsorverCompanheiroCaido`
	/// so exige `KO` + mesma zona), chegava a forma Perfeita, e o elo se VENCIA sozinho com zero input
	/// de jogador. E o congelamento anti-lag nunca engatava, porque com 40 cidadaos de pe esta funcao
	/// nunca devolvia nulo pra um chefe.
	/// ======================================================================================================
	/// </summary>
	/// <param name="soJogadores">
	/// Ver acima. `true` no NPC hostil (a regra do DM), `false` no corpo possuido (a fera e do dono e
	/// bate em tudo). Sem valor padrao de proposito: quem chamar tem que RESPONDER a pergunta.
	/// </param>
	private ServerPlayer? PresaDaFera(ServerPlayer fera, bool soJogadores)
	{
		// QUEM E A POSSE DIZ QUAL `oview`: o macaco (`Oozaru.dm`) ou a furia (`lssjbuff.dm`) -- as duas unicas
		// que caem no ramo do corpo possuido. A pergunta e o estado da FORMA e nao "quem armou o cerebro",
		// pelo mesmo motivo do cabecalho do `TickDosCorposSemDono`: quem sabe que o corpo e macaco e o
		// `Oozaru`, e um segundo registro disso seria a copia que envelhece.
		bool macaco = fera.Oozaru != Jandirus.Core.Forms.FormaOozaru.Nao;
		int raio = macaco ? TilesDaVistaDoMacaco : TilesDaFuria;

		// --- 1. A PRESA DE ANTES, enquanto ela nao sair da conta ---------------
		// Macaco: `if(container.target in oview(container))` -- raio E parede. Furia: `get_dist > LEGB_RANGE`
		// -- so o raio. Os crivos de pessoa (o de morto do `ForaDaVistaDaFera`, de pe, mesma zona, `soJogadores`) sao os da adocao.
		if (fera.PresaEngajada != 0
			&& _players.TryGetValue(fera.PresaEngajada, out ServerPlayer? antes)
			&& antes.Id != fera.Id && antes.Zone.Hash == fera.Zone.Hash
			&& !ForaDaVistaDaFera(fera, antes) && !antes.Ficha.KO && (!soJogadores || EhJogador(antes))
			&& !EhCopiaDeG12(antes.Id, fera.Id) && !ReferenceEquals(antes, _babidi)
			&& Jandirus.Core.Social.Fusao.DistanciaEmTilesDoDm(fera.Pos, antes.Pos, ZoneCollision.TileSize) <= raio
			&& (!macaco || LinhaDeVisaoLivre(fera, antes)))
			return antes;

		// --- 2. ADOTAR: o mais perto dentro do raio E a vista ------------------
		ServerPlayer? melhor = null;
		float perto = float.MaxValue;

		foreach (ServerPlayer o in ZoneList(fera.Zone.Hash))
		{
			if (o.Id == fera.Id || ForaDaVistaDaFera(fera, o) || o.Ficha.KO) continue;
			if (soJogadores && !EhJogador(o)) continue;
			// A COPIA DELA NAO E PRESA (v0.2.1). *"Ataca tudo o que ve"* e a copia da Divisao do Corpo nasce a um passo
			// de quem se dividiu: desde que o corpo possuido usa as tecnicas do dono, a fera fazia a copia e passava a
			// luta batendo nela. A copia e o proprio corpo, dividido -- e nao outro corpo que ela ve.
			if (EhCopiaDeG12(o.Id, fera.Id)) continue;
			// (2026-10-18) O OLHO DE QUEM OBSERVA UMA NAVE nao e presa: ninguem o ve, e o corpo dele esta na ponte -- ver `GameServer.NaveObservar.cs`.
			if (EhOlhoDeFora(o)) continue;
			// (2026-11-13, o pedido 232) O BABIDI NAO E PRESA: o laco do macaco nao pergunta se da pra atacar (logo abaixo), e o escudo dele
			// dura o Fat Boo inteiro -- o macaco o adotaria, por estar mais perto, e passaria a furia socando o ar ao lado do Boo.
			if (ReferenceEquals(o, _babidi)) continue;
			// `!M.attackable` -- so a furia pergunta (`lssjbuff.dm:618`); o laco do macaco nao (`Oozaru.dm:191`).
			if (!macaco && o.Combate is { Intocavel: true }) continue;
			if (Jandirus.Core.Social.Fusao.DistanciaEmTilesDoDm(fera.Pos, o.Pos, ZoneCollision.TileSize) > raio) continue;
			float d2 = (o.Pos - fera.Pos).LengthSquared;
			if (d2 >= perto) continue;
			// A LINHA DE VISAO POR ULTIMO: e a pergunta cara (uma amostra a cada meio tile), e so quem ja
			// passou no raio e ja ganharia do melhor de ate aqui chega nela.
			if (!LinhaDeVisaoLivre(fera, o)) continue;
			perto = d2; melhor = o;
		}

		// NAO HA CAMPO PRA LIMPAR NO CAMINHO DE VOLTA -- a mesma disciplina do `PresaDoHostil`.
		fera.PresaEngajada = melhor?.Id ?? 0;
		return melhor;
	}

	/// <summary>
	/// (2026-12-08, pedido 318) O MORTO QUE A FERA NAO VE -- o crivo de morto do <see cref="PresaDaFera"/>, na presa de antes e na
	/// adocao. A fera MORTA (o fantasma de pe do Outro Mundo possuido) ve todo corpo de pe, vivo ou morto de pe, e pula so o CADAVER
	/// (<see cref="EhCadaver"/>): no Outro Mundo todo mundo esta morto, e com o `dead` cru ela nao achava presa nenhuma -- so passeava.
	/// A fera VIVA continua como era (pula todo morto, o de pe inclusive): o pedido do dono e o morto, e o vivo nao muda.
	/// </summary>
	private static bool ForaDaVistaDaFera(ServerPlayer fera, ServerPlayer o) =>
		fera.Ficha.dead ? EhCadaver(o) : o.Ficha.dead;

	/// <summary>
	/// O RAIO DA VISTA DO MACACO, em tiles de `get_dist`. **LITERAL**: `oview(container)` sem numero
	/// (`Oozaru.dm:191`, `:196`) e o `world.view`, que o `World.dm` nao muda -- o padrao do BYOND, 5.
	/// </summary>
	private const int TilesDaVistaDoMacaco = 5;

	/// <summary>O raio da furia lendaria. **LITERAL**: `#define LEGB_RANGE 10` (`lssjbuff.dm:569`).</summary>
	private const int TilesDaFuria = 10;

	/// <summary>
	/// PRA ONDE A FERA VAI QUANDO NAO HA NINGUEM. Um ponto 200 px a frente, numa direcao que troca
	/// a cada 4 s -- o macaco vagando e derrubando o que estiver no caminho.
	///
	/// FUNCAO PURA de (id, balde de tempo): nao ha campo de "destino atual" pra guardar, sanear e
	/// esquecer de limpar. Como o ponto e recalculado a partir da posicao ATUAL a cada tique, ele
	/// nunca e alcancado -- e o que faz a fera ANDAR na direcao em vez de parar num alvo.
	/// </summary>
	private Vec2 RumoDaFera(ServerPlayer fera)
	{
		// splitmix64 em cima de (id, balde): mistura barata e deterministica. `_rng` NAO serve
		// aqui -- ele daria uma direcao nova a cada tique e a fera tremeria no lugar.
		ulong h = (ulong)fera.Id * 0x9E3779B97F4A7C15UL ^ (ulong)(NowMs() / 4000) * 0xBF58476D1CE4E5B9UL;
		h ^= h >> 30; h *= 0xBF58476D1CE4E5B9UL;
		h ^= h >> 27; h *= 0x94D049BB133111EBUL;
		h ^= h >> 31;

		double ang = h % 3600 / 3600.0 * Math.Tau;
		return fera.Pos + new Vec2((float)Math.Cos(ang), (float)Math.Sin(ang)) * 200f;
	}

	/// <summary>
	/// ============================ ESTE CORPO AINDA E DE QUEM ESTA NA TELA? ============================
	/// NAO, se ele tem <see cref="ServerPlayer.Cerebro"/>: quem o dirige e o <see cref="TickDosCorposSemDono"/>.
	/// E a MESMA verdade que decide dirigir, e nao uma segunda conta que precisa concordar com ela --
	/// duas contas um dia discordam, e o resultado seria um jogador com o input bloqueado e ninguem
	/// dirigindo: uma estatua sem explicacao.
	///
	/// ISTO ERA `OozaruSemControle`, e o `Oozaru != Nao` que ele tinha a mais foi DELETADO junto com o
	/// nome. Ele existia so "pra ninguem confundir com o clone", e nao protegia nada: clone nao tem
	/// `Peer`, entao nao manda input nem recebe snapshot -- ele nunca chegava a estas perguntas. O que
	/// o nome antigo escondia e que a regra nao e do macaco: e de QUALQUER corpo que o servidor esteja
	/// dirigindo. O proximo (uma possessao, um controle mental, um NPC que toma um corpo) ja nasce
	/// obedecendo, em vez de repetir esta caca.
	/// ============================================================================================
	/// </summary>
	private static bool SemAsRedeas(ServerPlayer pl) => pl.Cerebro != null;

	/// <summary>
	/// (2026-12-10, o pedido 370) ESTE CORPO ESTA EM BERSERK? Sim enquanto uma POSSE o dirige (<see cref="ServerPlayer.CerebroDaPosse"/>):
	/// o Oozaru sem controle, a furia lendaria nao dominada e o Majin insano, as tres pelo funil `AssumirOCorpo`. Nao e o
	/// <see cref="SemAsRedeas"/>: a mente propria de um NPC tambem e cerebro, e ela nao e perder o controle. Quem pergunta e o funil
	/// que anota o agressor, o `MarcarAgressao` -- (2026-12-10, o pedido 379) o impacto do tiro de ki passa por ele, e a pergunta que o
	/// `Acertar` fazia saiu; (2026-12-11, o pedido 380) ela ficou la so pro tiro de ARMA, que continua por fora do funil, como antes --
	/// ver <see cref="ServerPlayer.AgressorEmBerserk"/>.
	/// </summary>
	private static bool EmBerserk(ServerPlayer pl) => pl.CerebroDaPosse != null;

	/// <summary>
	/// ============================ O CORPO LARGA O QUE O DONO MANDOU ============================
	/// Chamado no instante em que o servidor assume um corpo, por QUALQUER motivo. Sem isto o ultimo
	/// pacote de input fica pendurado e o primeiro instante da posse e o boneco deslizando na direcao
	/// em que o jogador estava indo.
	///
	/// O QUE FICAVA PENDURADO, e nenhum destes morre sozinho:
	///   * `Correndo` -- o `EstadoDe` calcula `Correndo &amp;&amp; Moving`, e a IA repoe o `Moving` no
	///     tique seguinte; pior, o `dashing` continuava valendo na conta de dano (+2 pra quem bate,
	///     x1,25 pra quem apanha) pela posse inteira;
	///   * `QuerSubir`/`QuerDescer` -- sao PEDIDOS continuos que so morrem quando o proximo pacote de
	///     input diz o contrario, e o cliente para de mandar input agora (ver `LocalPlayer`). Quem for
	///     possuido com a tecla de subir apertada subiria pra sempre, drenando Ki, sem nada explicando
	///     por que;
	///   * a guarda -- um corpo dirigido pela IA que continuasse aparando por conta do dono seria a
	///     unica parte dele que ainda obedece;
	///   * **a CARGA DE KI** -- e esta faltava. `Carregando` PRENDE o corpo (o portao do `Input`
	///     recusa andar carregando, e agora o `PodeMexerOCorpo` diz isso pros dois lados), entao
	///     quem fosse possuido com o C apertado ficaria plantado no chao com aura acesa **pela posse
	///     inteira**, sem nada explicando por que a fera nao anda. E o `PararCarga` e o unico
	///     caminho que desliga as tres partes do estado juntas (a flag, a aura e o efeito no
	///     cliente) -- zerar `pl.Carregando` na mao deixaria o zumbido tocando.
	///
	/// ============================ E FOI POR ISTO QUE ESTA FUNCAO DEIXOU DE SER `static` ============================
	/// `PararCarga` e de instancia (ela manda pacote). O `static` daqui era o que fazia a falta
	/// passar despercebida: nao dava pra chamar, entao ninguem tentou.
	/// ========================================================================================================
	///
	/// ============================ ISTO ERA O MIOLO DO `TomarAsRedeas` DO OOZARU ============================
	/// Saiu de la e veio pra ca junto com o <see cref="SemAsRedeas"/> e o <see cref="DevolverAsRedeas"/>,
	/// pelo mesmo motivo que aquele comentario ja dava: **a regra nao e do macaco**. Com a furia
	/// lendaria virando a segunda possessao do jogo, deixa-la la significaria copiar seis linhas -- e
	/// a copia que esquecesse o `dashing` daria um bug de DANO que ninguem ligaria a possessao.
	/// ================================================================================================
	/// </summary>
	private void LargarOInput(ServerPlayer pl)
	{
		pl.Moving = false;
		pl.Correndo = false;
		pl.Ficha.dashing = false;
		pl.QuerSubir = false;
		pl.QuerDescer = false;
		pl.Combate.Guardar(false);
		PararCarga(pl);

		// O TREINO E A MEDITACAO TAMBEM SAO DO DONO (2026-10-09: *"ele fica andando meditando tomado pela
		// IA"*). E do `Ficha.med` que sai a POSE que todo mundo ve (`ServerPlayer.Pose`) e o ganho de quem
		// medita; num corpo que a IA dirige os dois ficavam ligados ate o dono apertar M de novo -- e o
		// pacote dele agora nem chega (`ComandoDeCorpo`).
		pl.Ficha.train = false;
		pl.Ficha.med = false;
	}

	/// <summary>
	/// DEVOLVE O CORPO AO DONO. Fim de prazo, rabo cortado, a lua que se foi, morte (a fera) ou a furia
	/// passando (o Legendary) -- em todos, a posse acabando E o unico jeito de recuperar as redeas.
	///
	/// So mexe em corpo POSSUIDO POR POSSESSAO (`DonoDoClone == 0`): tirar o cerebro de um clone o
	/// deixaria parado pra sempre no bolso da mente, vivo e burro.
	///
	/// MORA AQUI E NAO NO ARQUIVO DO OOZARU desde que passou a ter dois chamadores -- ver
	/// <see cref="LargarOInput"/> pro mesmo argumento, e o rodape do `GameServer.Oozaru.cs`, que ja
	/// dizia onde estas tres funcoes deviam morar.
	/// </summary>
	private void DevolverAsRedeas(ServerPlayer pl)
	{
		// A GUARDA E A **POSSE**, e nao mais "tem cerebro". Ver <see cref="ServerPlayer.CerebroDaPosse"/>:
		// com NPC virando Oozaru, `Cerebro != null` deixou de querer dizer "alguem tomou este corpo" --
		// e com a guarda antiga esta funcao apagava a MENTE de um NPC que so estava saindo da forma.
		if (pl.CerebroDaPosse == null || pl.DonoDoClone != 0) return;
		pl.CerebroDaPosse = null;

		// E O CORPO VOLTA PRO QUE ELE TINHA ANTES: nulo pro jogador (o dono na tela volta a mandar),
		// a mente propria pro NPC. Ver <see cref="MentePropriaDe"/>.
		pl.Cerebro = MentePropriaDe(pl);
		pl.Moving = false;
		pl.LastInputMs = NowMs();   // senao o primeiro input do dono valeria pelo tempo todo da possessao
		// nao avisa: quem chama ja esta dizendo POR QUE a posse acabou -- e "o corpo volta a ser seu"
		// colado em "a fera se cansa" e a mesma frase duas vezes.
	}

	/// <summary>
	/// ============================ O SERVIDOR ASSUME ESTE CORPO -- O FUNIL UNICO DA POSSE ============================
	/// As duas possessoes do jogo (a fera do Oozaru, a furia lendaria) montam temperos DIFERENTES e
	/// entram pela MESMA porta -- e ela existe porque a posse deixou de ser uma atribuicao: alem de
	/// pendurar o cerebro, ela marca a <see cref="ServerPlayer.CerebroDaPosse"/> (sem a qual a
	/// devolucao nao sabe o que devolver) e larga o input do dono.
	///
	/// Tres linhas em dois lugares e exatamente o defeito que este arquivo ja registra ter consertado
	/// duas vezes (`LargarOInput`, `DevolverAsRedeas`): a copia que esquece uma delas nao quebra nada
	/// no dia em que e escrita.
	/// ==========================================================================================================
	/// </summary>
	private void AssumirOCorpo(ServerPlayer pl, Cerebro cerebro)
	{
		pl.CerebroDaPosse = cerebro;
		pl.Cerebro = cerebro;

		// O CORPO PARA DE FAZER O QUE O DONO MANDOU antes de quem assumiu comecar a agir. Pro NPC isto
		// e quase todo no-op (ele nao tem input pendurado), menos a CARGA DE KI -- um NPC que estivesse
		// carregando quando a lua o pegou ficaria plantado com aura acesa pela forma inteira.
		LargarOInput(pl);
	}

	/// <summary>
	/// ============================ O CEREBRO QUE ESTE CORPO TEM QUANDO NINGUEM O POSSUI ============================
	/// Nulo pro jogador: o corpo dele nao pensa sozinho, quem o dirige e a tela.
	///
	/// Pro NPC e a mente que ele NASCEU tendo, remontada pelo mesmo `Temperamento.Montar` do
	/// nascimento (<see cref="CerebroDeNascimento"/>) -- mesmo molde, mesma semente, mesmos numeros.
	///
	/// **REMONTAR E NAO GUARDAR, e a escolha e de desenho e nao de economia.** Guardar o objeto antigo
	/// numa segunda gaveta devolveria junto o ESTADO vivo dele: o plano em curso, o relogio de decisao,
	/// a leitura de capacidades. Um NPC que passou trezentos segundos sendo um macaco de dez metros nao
	/// tem por que voltar retomando a ideia que teve antes de a lua nascer -- e o proprio `Cerebro`
	/// desfasa a leitura cara por semente, entao remontar poe o corpo de volta na fase certa em vez de
	/// numa fase de cinco minutos atras.
	///
	/// E remontar tambem e o lado seguro do OUTRO risco: uma gaveta a mais e uma gaveta que alguem
	/// esquece de limpar, e um cerebro velho pendurado num corpo que trocou de molde e um bug mudo.
	/// ==========================================================================================================
	/// </summary>
	private static Cerebro? MentePropriaDe(ServerPlayer pl) =>
		pl.Papel == null ? null : CerebroDeNascimento(pl.Papel);

	/// <summary>
	/// ============================ O QUE OS DEDOS DO DONO NAO PODEM MAIS FAZER ============================
	/// Os comandos que MEXEM NO CORPO. Enquanto o servidor dirige, eles nao chegam -- e o dono dizia:
	/// "eu ainda posso tentar mexer ai ele faz animaçao mas continua deslizando".
	///
	/// A recusa mora no SERVIDOR e nao so no cliente por um motivo velho deste arquivo: um cliente
	/// modificado continuaria socando com o corpo da fera. O cliente tambem se trava (ver
	/// `LocalPlayer`), mas isso e cortesia -- pra o dono nao ver a animacao de um golpe que nao vai
	/// acontecer.
	///
	/// ============================ O `Activity` (T/M) ENTROU NA LISTA EM 2026-10-09 ============================
	/// Ele ficava de fora de proposito: no DM o `Meditate` passa com o `ctrlParalysis` ligado e o
	/// `angertick` do buff conta (`Oozaru.dm:164-166`) -- "meditar e a saida da fera". So que a saida
	/// nunca chegou antes do prazo (o bloco do freio em `Core/Forms/Oozaru.cs` faz a conta), e o que
	/// sobrava era o que o dono viu e relatou como defeito: *"ta dando pre meditar na forma de oozaru ai
	/// ele fica andando meditando tomado pela IA"* -- o `Ficha.med` ligado num corpo que a IA dirige, a
	/// pose de meditar andando pelo mapa e o ganho de meditacao correndo junto.
	///
	/// Quem perdeu as redeas nao medita nem treina. As outras duas pontas da regra: o `LargarOInput`
	/// (o que ja estava ligado desliga na hora da posse) e o `DefinirAtividade` (a fera que o dono ainda
	/// dirige tambem nao medita).
	/// ==========================================================================================================
	///
	/// O QUE NAO ESTA NA LISTA, E POR QUE:
	///   * falar, menus, ficha, aba de cargo -- nada disso e o corpo. Perder as redeas nao e perder
	///     a boca nem a interface.
	/// ================================================================================================
	/// </summary>
	private static bool ComandoDeCorpo(Protocol.C2S id) => id is Protocol.C2S.Action
		or Protocol.C2S.Guard or Protocol.C2S.Carregar or Protocol.C2S.Habilidade
		or Protocol.C2S.Transformar or Protocol.C2S.Zanzoken
		or Protocol.C2S.TreinoTecla or Protocol.C2S.RespiracaoTecla
		|| (id == Protocol.C2S.Activity && !Jandirus.Core.Forms.Oozaru.FeraMeditaDeTeste);
}

public sealed partial class GameServer
{
	// (2026-12-19, o pedido 452) Rondas locais, separadas das ondas que descem atras de uma pessoa.
	// O posto e uma vizinhanca em uso. O centro fica fixo enquanto houver gente perto. Dois visitantes
	// proximos compartilham os mesmos guardas, mesmo quando ha mais de uma busca sobre aquele lugar.
	private sealed class Posto452(ZoneKey zona, Vec2 centro)
	{
		public readonly ZoneKey Zona = zona;
		public readonly Vec2 Centro = centro;
		public readonly bool Nave = Espaco.EhEspaco(zona);
		public bool Guarda;
		public int Faixa = -1, Nivel, Responsavel;
		public double Poder;
		public readonly int[] Ids = new int[6];
		public readonly long[] ReporEm = new long[6];
		public int Vagas => Faixa switch { 2 => Nave ? 4 : 6, 1 => 2, 0 => 1, _ => 0 };
	}

	private sealed class Ronda452(Posto452 posto)
	{
		public readonly Posto452 Posto = posto;
		public int Responsavel = posto.Responsavel, Nivel = posto.Nivel;
		public int Alvo;
		public FichaDaPatrulha? Ficha;
		public Vec2 Destino;
		public long MudarEm;
	}

	private readonly List<Posto452> _postos452 = [];
	private readonly HashSet<ulong> _comMoradores452 = [];
	private readonly Dictionary<int, Ronda452> _rondas452 = [];
	private readonly List<ServerPlayer> _visitantes452 = [], _vigias452 = [], _suspeitos452 = [];
	private readonly List<(ServerPlayer Pl, BuscaGalactica Busca)> _buscasDaRonda452 = [];
	private ulong _lugarDaRonda452 = 0x4520_0000UL;

	// (2026-12-19, o pedido 452) So pares com pelo menos um agente das novas rondas. Um jogador da Patrulha
	// continua participando do combate normal, e o Deus da Destruicao nao pertence ao esquadrao de agentes.
	private bool ColegasDeRonda452(int a, int b)
	{
		if (_rondas452.Count == 0) return false;
		bool rondaA = _rondas452.ContainsKey(a), rondaB = _rondas452.ContainsKey(b);
		if (!rondaA && !rondaB) return false;
		return (rondaA || (_patrulheiroDe.ContainsKey(a) && !_billsDaPatrulha.Contains(a)))
			&& (rondaB || (_patrulheiroDe.ContainsKey(b) && !_billsDaPatrulha.Contains(b)));
	}

	private bool NaveDaRonda452(int id) => _rondas452.Count > 0 && _rondas452.TryGetValue(id, out var r) && r.Posto.Nave;
	private bool RondaSobre452(int id, int alvo) => _rondas452.TryGetValue(id, out var r) && r.Alvo == alvo;

	private void LiberarRonda452(Posto452 posto, int vaga)
	{
		int id = posto.Ids[vaga];
		posto.Ids[vaga] = 0;
		if (!_rondas452.Remove(id)) return;
		// (2026-12-19, o pedido 452) Encerrar tambem as disputas e tiros ainda vivos quando a busca muda de setor.
		SoltarDoEmbateDeKi(id);
		SoltarDoRaio(id);
		LimparProjeteisDeUmDono(id, posto.Zona.Hash);
		_contraFeixeLivreEm.Remove(id);
		if (_players.TryGetValue(id, out var npc)) RemoverNpc(npc);
	}

	private void ZerarRondas452()
	{
		foreach (var posto in _postos452)
			for (int i = 0; i < posto.Ids.Length; i++) LiberarRonda452(posto, i);
		_postos452.Clear();
		_buscasDaRonda452.Clear();
		_vigias452.Clear();
		_visitantes452.Clear();
		_suspeitos452.Clear();
		_comMoradores452.Clear();
	}

	// (2026-12-19, o pedido 452) Avistamento real no chao ou em orbita. Um passageiro dentro da nave,
	// um fugitivo oculto e alguem atras de uma parede nao sao denunciados por proximidade no mapa.
	private bool Enxerga452(ServerPlayer vigia, ServerPlayer alvo)
	{
		if (vigia == alvo || !vigia.Zone.Equals(alvo.Zone) || alvo.Ficha.dead || alvo.Ficha.KO || vigia.Ficha.dead || vigia.Ficha.KO) return false;
		float raio = (Espaco.EhEspaco(vigia.Zone) ? 18 : 10) * ZoneCollision.TileSize;
		if ((vigia.Pos - alvo.Pos).LengthSquared > raio * raio || EstaOculto(alvo.Id) || _cegoAte.GetValueOrDefault(vigia.Id) > NowMs()) return false;
		if (_rondas452.TryGetValue(vigia.Id, out var r) && r.Posto.Guarda)
			return MapaDaZonaOuCatalogo(vigia.Zone) is { } m && Exterior452(alvo.Zone, m, alvo.Pos) && !m.PathBlocked(vigia.Pos, alvo.Pos);
		return LinhaDeVisaoLivre(vigia, alvo);
	}

	// (2026-12-19, o pedido 452) Um crime pode trocar a mancha entre dois pulsos. Ate a retirada
	// dos antigos efetivos eles ainda estao na lista de corpos, mas ja nao podem deslocar outra busca.
	private bool EmServico452(ServerPlayer vigia)
	{
		if (!_rondas452.TryGetValue(vigia.Id, out var r)) return true;
		var posto = r.Posto;
		if (!posto.Zona.Equals(vigia.Zone) || OndeEsta452(vigia) is not { } pos) return false;
		if (posto.Guarda && (!_comMoradores452.Contains(vigia.Zone.Hash) || (vigia.Pos - posto.Centro).LengthSquared > 8 * Tile412 * (8 * Tile412))) return false;

		foreach (var suspeito in _suspeitos452)
			if (BuscaDoProcurado452(suspeito) is { } b && b.Faixa(pos) > 0) return !posto.Guarda;
		return posto.Guarda;
	}

	private void TickRondas452()
	{
		if (PatrulhaNaoCacaDeTeste || _patrulha.Count == 0)
		{
			ZerarRondas452();
			return;
		}

		// (2026-12-19, o pedido 452) Uma passagem pelas entidades por segundo. Apenas os jogadores
		// pedem postos e apenas os procurados sao comparados com os vigias, fora do tique da IA.
		_visitantes452.Clear();
		_suspeitos452.Clear();
		_comMoradores452.Clear();
		_vigias452.Clear();
		_buscasDaRonda452.Clear();
		foreach (var p in _players.Values)
		{
			if (p.Ficha.dead) continue;
			if (MoradorDoCerco(p)) _comMoradores452.Add(p.Zone.Hash);
			if (p.Ficha.KO) continue;
			if (_rondas452.ContainsKey(p.Id) || (_patrulheiroDe.ContainsKey(p.Id) && !_billsDaPatrulha.Contains(p.Id)))
			{
				_vigias452.Add(p);
				continue;
			}
			if ((p.Peer == null && !PatrulhaVeCorpoSemTelaDeTeste) || !EhPessoa(p)) continue;
			var ficha = FichaOuNulo(p);
			if (ficha != null && ficha.PresoAte > NowMs()) continue;
			bool procurado = ficha != null && Jandirus.Core.Npc.PatrulhaGalactica.Nivel(ficha.Pontos) > 0;
			if (procurado) _suspeitos452.Add(p);
			if (p.Zone.Kind == ZoneKey.KindInterior || NaZonaDaPrisao(p.Zone)) continue;
			if (!Espaco.EhEspaco(p.Zone) && (!Espaco.EhPlaneta(p.Zone) || ZonaMorta(p.Zone) || ZonaCondenada(p.Zone))) continue;
			_visitantes452.Add(p);
			if (!procurado && !EhOlhoDeFora(p) && ficha is { Membro: true }) _vigias452.Add(p);
		}

		foreach (var pl in _suspeitos452)
		{
			var busca = BuscaDoProcurado452(pl);
			if (pl.Zone.Kind != ZoneKey.KindInterior && OndeEsta452(pl) is { } pos && (busca == null || busca.Faixa(pos) == 0))
			{
				foreach (var vigia in _vigias452)
				{
					if (!Enxerga452(vigia, pl) || !EmServico452(vigia)) continue;
					Avistar452(pl);
					busca = BuscaDoProcurado452(pl);
					break;
				}
			}
			if (busca != null) _buscasDaRonda452.Add((pl, busca));
		}
		if (_suspeitos452.Count == 0)
		{
			ZerarRondas452();
			return;
		}

		foreach (var posto in _postos452) posto.Faixa = -1;
		foreach (var p in _visitantes452)
			if (OndeEsta452(p) is { } pos) AtivarPosto452(p, pos);

		long agora = NowMs();
		for (int k = _postos452.Count - 1; k >= 0; k--)
		{
			var posto = _postos452[k];
			for (int i = 0; i < posto.Ids.Length; i++)
			{
				if (i >= posto.Vagas) LiberarRonda452(posto, i);
				else ManterVaga452(posto, i, agora);
			}
			if (posto.Faixa < 0) _postos452.RemoveAt(k);
		}
	}

	// (2026-12-19, o pedido 452) Um unico guarda por capital habitada, mesmo fora da mancha. Na Terra e nos demais
	// mundos com bairros, o marco e a primeira praca. Em Namek o Patriarca e o povo nascem perto do berco.
	// O mundo sorteado so entra se ja tem cidade. Nao geramos um mapa so para guarnecer a praca.
	private Vec2? CapitalHabitada452(ZoneKey zona)
	{
		if (zona.Kind == ZoneKey.KindPremade)
		{
			if (!TemPovo(zona.Name)) return null;
			if (zona.Name == "Namek") return PontoDeNascimento(zona);
			foreach (var praca in Pracas412)
				if (praca.Zona.Equals(zona)) return praca.Ponto();
			return null;
		}
		return CidadeDa(zona) is { } c ? new Vec2((c.CentroX + .5f) * Tile412, (c.CentroY + .5f) * Tile412) : null;
	}

	private bool Exterior452(ZoneKey zona, ZoneCollision mapa, Vec2 p)
	{
		int x = (int)MathF.Floor(p.X / Tile412), y = (int)MathF.Floor(p.Y / Tile412);
		if (mapa.CasaDoBairro(x, y) || mapa.NasceuDentro(x, y) || mapa.Coberta(x, y) || DentroDeBase(zona, p)) return false;
		if (CidadeDa(zona) is { } c)
			foreach (var casa in c.Casas)
				if (casa.Contem(x, y)) return false;
		return true;
	}

	private void AtivarPosto452(ServerPlayer p, Vec2 pos)
	{
		int faixa = 0, nivel = 0, responsavel = 0;
		double poder = 0;
		foreach (var (alvo, busca) in _buscasDaRonda452)
		{
			int f = busca.Faixa(pos);
			if (f == 0 || f < faixa) continue;
			double bp = Math.Max(alvo.Ficha.BP, alvo.Ficha.expressedBP) * Jandirus.Core.Npc.PatrulhaGalactica.Forca(busca.Nivel);
			if (f == faixa && bp <= poder) continue;
			faixa = f;
			nivel = busca.Nivel;
			responsavel = alvo.Id;
			poder = bp;
		}
		Vec2 centro = p.Pos;
		if (faixa == 0)
		{
			if (Espaco.EhEspaco(p.Zone) || !_comMoradores452.Contains(p.Zone.Hash) || CapitalHabitada452(p.Zone) is not { } capital) return;
			const float ativo = 48 * ZoneCollision.TileSize;
			if ((p.Pos - capital).LengthSquared > ativo * ativo) return;
			centro = capital;
			nivel = 1;
			poder = 1000;
		}

		const float perto = 28 * ZoneCollision.TileSize;
		Posto452? posto = null;
		foreach (var outro in _postos452)
		{
			if (outro.Guarda != (faixa == 0) || !outro.Zona.Equals(p.Zone) || (outro.Centro - centro).LengthSquared > perto * perto) continue;
			posto = outro;
			break;
		}
		if (posto == null)
		{
			posto = new Posto452(p.Zone, centro) { Guarda = faixa == 0 };
			_postos452.Add(posto);
		}
		if (faixa < posto.Faixa || (faixa == posto.Faixa && poder <= posto.Poder)) return;
		posto.Faixa = faixa;
		posto.Nivel = nivel;
		posto.Responsavel = responsavel;
		posto.Poder = poder;
	}

	// (2026-12-19, o pedido 452) Os postos novos espalham agentes pelo terreno livre. Para caminhar,
	// sorteie trechos curtos e desimpedidos, sem usar interiores nem nascer sobre agua ou dentro de bases.
	private Vec2? PontoDeRonda452(Posto452 posto, Vec2? de = null)
	{
		const int t = ZoneCollision.TileSize;
		ZoneCollision? mapa = posto.Nave ? null : MapaDaZonaOuCatalogo(posto.Zona);
		if (!posto.Nave && mapa == null) return null;
		for (int i = 0; i < 24; i++)
		{
			double a = _rng.NextDouble() * Math.Tau;
			float r = t * (posto.Guarda ? _rng.Next(2, 6) : de.HasValue ? _rng.Next(3, 9) : _rng.Next(6, 14));
			Vec2 p = (de ?? posto.Centro) + new Vec2((float)Math.Cos(a), (float)Math.Sin(a)) * r;
			if ((p - posto.Centro).LengthSquared > 18 * t * (18 * t)) continue;

			if (mapa != null)
			{
				int x = (int)MathF.Floor(p.X / t), y = (int)MathF.Floor(p.Y / t);
				if (!mapa.ServeDeChao(x, y)) continue;
				p = mapa.CentroDaCelula(x, y);
				if (!Exterior452(posto.Zona, mapa, p)) continue;
				if (de is { } onde && mapa.PathBlocked(onde, p)) continue;
			}
			else
			{
				bool dentro = false;
				foreach (var (_, busca) in _buscasDaRonda452)
					if (busca.Faixa(p) >= posto.Faixa) { dentro = true; break; }
				if (!dentro) continue;
			}

			bool livre = true;
			if (!de.HasValue)
			{
				foreach (var visitante in _visitantes452)
					if (posto.Zona.Equals(visitante.Zone) && (visitante.Pos - p).LengthSquared < 3 * t * (3 * t)) { livre = false; break; }
				if (!livre) continue;
				foreach (int id in posto.Ids)
					if (id != 0 && _players.TryGetValue(id, out var outro) && (outro.Pos - p).LengthSquared < 3 * t * (3 * t)) { livre = false; break; }
			}
			if (livre) return p;
		}
		return null;
	}

	private void ManterVaga452(Posto452 posto, int i, long agora)
	{
		int id = posto.Ids[i];
		if (id != 0 && (!_players.TryGetValue(id, out var anterior) || anterior.Ficha.dead || anterior.Ficha.KO || !anterior.Zone.Equals(posto.Zona)))
		{
			// (2026-12-19, o pedido 452) Quem venceu uma ronda tem folga. Nao nasce um substituto no segundo seguinte.
			LiberarRonda452(posto, i);
			posto.ReporEm[i] = agora + (long)(1000 * Jandirus.Core.Npc.PatrulhaGalactica.SegundosEntreOndas(posto.Nivel));
			return;
		}
		if (id == 0)
		{
			if (agora < posto.ReporEm[i] || PontoDeRonda452(posto) is not { } onde) return;
			if (NascerAgente452(posto.Zona, onde, posto.Poder, _lugarDaRonda452++) is not { } novo) return;
			posto.Ids[i] = id = novo.Id;
			_rondas452[id] = new Ronda452(posto) { Destino = onde };
		}

		var npc = _players[id];
		var ronda = _rondas452[id];
		// (2026-12-19, o pedido 452) Nao herdar a forca de outro procurado nem recuperar recursos ao trocar o foco.
		if (ronda.Responsavel != posto.Responsavel || ronda.Nivel != posto.Nivel)
		{
			ronda.Responsavel = posto.Responsavel;
			ronda.Nivel = posto.Nivel;
			var f = npc.Ficha;
			double vida = f.HP, ki = f.Ki;
			f.BP = Math.Max(1, posto.Poder);
			f.Statify();
			f.PowerLevel();
			f.HP = vida;
			f.Ki = Math.Min(f.MaxKi, ki);
		}
		if (posto.Guarda) return;
		ronda.Alvo = 0;
		ronda.Ficha = null;
		float melhor = float.MaxValue;
		foreach (var (alvo, _) in _buscasDaRonda452)
		{
			if (!Enxerga452(npc, alvo)) continue;
			float d = (alvo.Pos - npc.Pos).LengthSquared;
			if (d >= melhor) continue;
			ronda.Alvo = alvo.Id;
			ronda.Ficha = FichaOuNulo(alvo);
			melhor = d;
		}
		if (ronda.Alvo == 0 && (agora >= ronda.MudarEm || !npc.Moving || (npc.Pos - ronda.Destino).LengthSquared < 16 * 16))
		{
			ronda.Destino = PontoDeRonda452(posto, npc.Pos) ?? posto.Centro;
			ronda.MudarEm = agora + _rng.Next(2500, 4501);
		}
	}

	// (2026-12-19, o pedido 452) A tripulacao acompanha o contato sem golpear de dentro do casco.
	// Em terra, quando o procurado some da vista o agente retoma a ronda no proprio setor.
	private bool GuiarRonda452(ServerPlayer npc, Ronda452 ronda, out ServerPlayer? presa, out Vec2 destino)
	{
		presa = null;
		destino = (ronda.Destino - npc.Pos).LengthSquared <= 12 * 12 ? npc.Pos : ronda.Destino;
		if (npc.Ficha.KO || npc.Ficha.dead || !npc.Zone.Equals(ronda.Posto.Zona)) { npc.Moving = false; return false; }
		if (ronda.Posto.Guarda) { npc.Moving = false; return false; }
		if (ronda.Alvo != 0)
		{
			if (ronda.Ficha is { } f && Jandirus.Core.Npc.PatrulhaGalactica.Nivel(f.Pontos) > 0
				&& _players.TryGetValue(ronda.Alvo, out var alvo) && Enxerga452(npc, alvo))
			{
				if (!ronda.Posto.Nave) presa = alvo;
				destino = ronda.Posto.Nave && (alvo.Pos - npc.Pos).LengthSquared < 64 * 64 ? npc.Pos : alvo.Pos;
			}
			else ronda.Alvo = 0;
		}
		return true;
	}
}
