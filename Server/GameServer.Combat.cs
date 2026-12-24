using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// COMBATE, LADO DO SERVIDOR.
///
/// Aqui e a excecao declarada ao "cliente calcula, servidor valida": o golpe e resolvido
/// SO AQUI. A razao e que a resolucao sorteia (pontaria, membro atingido, critico) e duas
/// pontas sorteando nunca chegam ao mesmo resultado. O cliente pede "socar" e recebe o
/// relato pronto -- ele nem sabe o BP de quem apanhou.
///
/// A CADENCIA E A TRAVA ANTI-CHEAT. Mandar o pacote de soco mil vezes por segundo nao adianta:
/// o servidor so aceita quando a recarga do proprio lutador zerou, e a recarga sai do
/// `Eactspeed` dele. O cliente recebe o mesmo numero na ficha (`SheetState.SocoMs`) pra nao
/// tentar o que vai ser recusado.
/// </summary>
public partial class GameServer
{
	/// <summary>
	/// **FULANO BATEU EM SICRANO.** O funil unico de "quem me agrediu, e quando".
	///
	/// ============================ ERAM OITO ATRIBUICOES SOLTAS, E ELE PRECISAVA DE DUAS ============================
	/// `vitima.UltimoAgressor = a.Id` estava escrito em oito lugares (soco, contra-ataque, punho
	/// espiritual, tecnicas G3, dano espalhado, Zanzo Clash), e o Zenkai era o unico leitor. Com o
	/// cidadao pacifico entrou um SEGUNDO campo -- o prazo do rancor --, e "acrescentar a linha nova
	/// em sete dos oito lugares" e literalmente o erro que este port ja registra como o mais
	/// repetido dele.
	///
	/// Entao a atribuicao virou funcao. O que ela escreve continua sendo o que estava escrito; o que
	/// mudou e que o proximo campo de agressao entra em UM lugar, e que um caminho de dano novo que
	/// esqueca de chamar isto e visivel (o cidadao nao revida) em vez de silencioso.
	/// ========================================================================================================
	///
	/// O prazo e o `combat_tag_duration` do original (90 s) -- ver <see cref="Povoamento.SegundosDeRancor"/>.
	/// </summary>
	private void MarcarAgressao(ServerPlayer vitima, ServerPlayer agressor)
	{
		if (agressor.Id == vitima.Id) return;   // ninguem guarda rancor de si mesmo

		// A TROCA DE GOLPES (dono, 2026-10-14): todo ataque que passa por aqui conta pra luta entre jogadores render, e o
		// gesto de ki sem tiro (o sopro, o rugido) paga o ganho dele em quem pegou -- ver `GameServer.Ganhos.cs`.
		RegistrarAtaque(agressor, vitima);
		PagarOGestoSemTiro(agressor, vitima);
		// (2026-10-21) BATER DE VERDADE NUM HABITANTE ZERA A AMIZADE de quem bateu com ele (fora do treino dos dois) -- ver `AmizadeAoApanhar`
		// (`GameServer.Amizade.cs`). O rancor e o de sempre, logo abaixo.
		AmizadeAoApanhar(vitima, agressor);

		// ============================ HABITANTE QUE ACERTA HABITANTE ESTA TREINANDO (v0.2.1) ============================
		// O unico jeito de um cidadao acertar outro e a vida diaria: o SPAR da rotina (`GameServer.Rotina.cs`), o soco
		// dele que pega quem estava na frente, o tiro de um defensor que estoura ao lado do colega. Nenhum deles e
		// agressao -- e marcar como se fosse acendia o rancor de quem apanhou com um agressor que NAO e gente, o que no
		// `PresaDoNpc` cai na busca alargada do `provoke()` (*"ki kills / stale lastDamager -> widen the search"*,
		// `PlanetPopulation.dm:112-116`): o habitante saia do treino direto pra cima do JOGADOR mais perto, que nao
		// tinha encostado em ninguem. Medido na `--conquistateste`: a onda sem rancor voltou a vida diaria, um soldado
		// treinou com o outro e o que apanhou foi cacar o invasor.
		//
		// O DM nao tem este caso porque la habitante nao treina com habitante (*"AI nao ataca AI"*, `NPCAI.dm:439`): a
		// busca alargada so roda pro golpe de um jogador que ficou sem autor ou pro agressor que morreu. O spar e do
		// port, e a regra que o acompanha tambem. E o que ja estava marcado FICA: se um jogador bateu nele antes, o soco
		// do colega nao apaga de quem e o rancor (nem de quem e a morte, que a reputacao cobra pelo mesmo campo).
		// ================================================================================================================
		if (vitima.Papel is { Pacifico: true } && agressor.Papel is { Pacifico: true } && !TreinoDeHabitanteProvocaDeTeste) return;
		// (2026-10-18) E O POVO NAO GUARDA RANCOR DO SOLDADO DE SAGA, pelo mesmo motivo: o habitante so revida GENTE (`PresaDoNpc`), e o rancor de
		// um agressor que nao e gente cai na mesma busca alargada -- o Namekuseijin que apanhou do soldado do Freeza sairia batendo no JOGADOR mais
		// perto, que tinha vindo ajudar. Quem enfrenta a tropa sao os jogadores. Ver `GameServer.TropaDaSaga.cs`.
		// (2026-12-15, o pedido 391) O invasor interrompe o treino. Nao cobre a morte do parceiro anterior nem provoque
		// a busca alargada do habitante contra o primeiro jogador que aparecer. Isto inclui a tropa do chefe solto.
		if (vitima.Papel is { Pacifico: true } && _cercosDosViloes.TryGetValue(agressor, out _))
		{
			vitima.UltimoAgressor = agressor.Id;
			vitima.RancorAte = 0;
			vitima.AgressorEmBerserk = 0;
			return;
		}
		if (vitima.Papel is { Pacifico: true } && EhSoldado(agressor) && !SoldadoProvocaOPovoDeTeste) return;
		vitima.UltimoAgressor = agressor.Id;
		vitima.RancorAte = NowMs() + (long)(Jandirus.Core.Npc.Povoamento.SegundosDeRancor * 1000);
		// (2026-12-10, o pedido 370) ...E SE ELE BATEU EM BERSERK (`EmBerserk`: uma posse dirigindo o corpo dele). Reescrito a cada golpe,
		// como o `UltimoAgressor`: quem volta a si e bate de novo apaga a anotacao, e a morte desse habitante volta a ser cobrada dele --
		// ver `ServerPlayer.AgressorEmBerserk` e o `MorreuUmCorpoSemDono`.
		vitima.AgressorEmBerserk = EmBerserk(agressor) ? agressor.Id : 0;

		// (2026-10-26) O NPC QUE NAO E VILAO REVIDA NO LETAL quem o enfrenta FORA DO SPAR -- o pedido 83 do dono: *"npcs q nao sao viloes lutarem
		// no letal caso vc lute com eles fora do modo spar"*. O NPC (o corpo com papel) que nao e vilao, de golpe desligado, apanhando de quem
		// NAO e NPC (o jogador -- e o clone dele) de golpe letal, liga o dele pelo tempo do rancor -- e o desliga sozinho quando o rancor passa
		// (`LerPercepcao`). Quem ja nasceu letal (o chefe de saga) nao muda; quem bate no spar (o golpe desligado) continua apanhando de um NPC
		// que derruba e nao mata. O ANIMAL FICA DE FORA (o pedido fala dos NPCs; a caca no letal continua como era).
		if (vitima.Papel != null && !EhAnimal(vitima) && !EhVilao(vitima) && agressor.Papel == null && agressor.Combate?.Letal == true && !RevideNaoLetalDeTeste
			&& vitima.Combate is { } cv && (!cv.Letal || vitima.LetalDoRevideAte > 0))
		{
			cv.Letal = true;
			vitima.LetalDoRevideAte = vitima.RancorAte;
		}

		// ============================ E BATERAM NUM CORPO LARGADO? ELE ACORDA ============================
		// *"se elas TE BATEREM vc ACORDA da meditacao pro corpo real"* / *"caso alguem te bata vc volta
		// pro corpo principal"* -- o pedido do dono, pros dois sistemas, numa linha so.
		//
		// AQUI E NAO NO DANO, e a escolha e do DM: la o gancho e o `refresh_combat_tag()` do
		// `mind_dummy` (`MindMeditate.dm:147-149`), o mesmo proc que esta funcao porta, e o autor
		// explicou por que -- *"so this fires no matter the outcome"*. Golpe APARADO ou ESQUIVADO
		// tambem acorda: quem encostou no seu corpo te trouxe de volta, tenha ferido ou nao.
		//
		// E e por isso que o mecanismo pegou os dois sistemas de uma vez sem uma linha em cada: este
		// e o funil unico de agressao do port, e o proprio cabecalho acima ja tinha previsto que "o
		// proximo campo de agressao entra em UM lugar". Ver `GameServer.CorpoLargado.cs`.
		// ==========================================================================================
		AcordarNoCorpo(vitima);
	}

	/// <summary>
	/// A skill que deixa imagem remanescente (`misc.dm:35`, a `Afterimage Technique`).
	///
	/// O SERVIDOR E QUEM CONSULTA porque a lista de skills do outro e ficha -- ninguem precisa
	/// saber o que o adversario aprendeu, so precisa VER o vulto. Ver `HitEvent.Zanzo`.
	/// </summary>
	private const string PathDoZanzoken = "/datum/skill/ki/Afterimage";

	/// <summary>
	/// DEFEITO INJETADO (bancada `--conquistateste`, familia B): o soco de treino entre dois habitantes volta a marcar
	/// agressao -- quem apanhou ganha rancor de um agressor que nao e gente, e a busca alargada o manda atras do jogador
	/// mais perto. Ver <see cref="MarcarAgressao"/>.
	/// </summary>
	internal static bool TreinoDeHabitanteProvocaDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--chefesteste`, familia T): o golpe do soldado de saga num habitante marca rancor -- e a busca alargada manda o
	/// habitante atras do jogador mais perto. Ver <see cref="MarcarAgressao"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool SoldadoProvocaOPovoDeTeste;

	/// <summary>Segundos de carencia de quem acabou de renascer (ver CombatState.Carencia).</summary>
	private const double SegundosDeCarencia = 6;

	/// <summary>
	/// ALCANCE DO ARRANQUE COM CORRIDA (SHIFT + ESPACO), em pixels. Cinco tiles.
	///
	/// O original aceitava ate 15 tiles, mas la o alvo era ESCOLHIDO (`get_me_a_target`) antes.
	/// Cinco tiles e o que da pra ler na tela como "vou naquele ali" sem o personagem se jogar
	/// em cima de quem passou no canto.
	/// </summary>
	private const float AlcanceDoDash = 160f;

	/// <summary>
	/// ALCANCE DO ARRANQUE **QUANDO HA ALVO MARCADO**, em pixels. QUINZE tiles -- o numero do original.
	///
	/// ============================ O CORTE DE CINCO TILES ERA PELA BUSCA, NAO PELO GESTO ============================
	/// A justificativa escrita no <see cref="AlcanceDoDash"/> logo acima diz por que ele foi cortado:
	/// *"O original aceitava ate 15 tiles, mas la o alvo era ESCOLHIDO (`get_me_a_target`) antes"* --
	/// o medo e o personagem *"se jogar em cima de quem passou no canto"*. Esse medo e real e continua
	/// valendo pra busca por CONE, que adivinha em quem voce quis bater.
	///
	/// Mas o port TEM o alvo escolhido: e o <see cref="Marcado"/>. Quem marcou alguem ja disse "vou
	/// naquele ali", e nao ha canto nenhum de onde alguem possa passar. Entao a condicao do DM se porta
	/// inteira, com o numero dele: `get_dist(src.loc,target.loc) < 15` (`attack_bck.dm:78`).
	///
	/// ============================ E E ISTO QUE FECHA O RELATO DO SOCO FORTE ============================
	/// **No DM, todo golpe pesado que encosta chama o Impact sem sorteio** (`attack cmn.dm:110-118`: o
	/// leve depende de `prob`, o pesado cai direto no `else`). O port SORTEIA o pesado tambem, a pedido do
	/// dono -- `prob(check*10*3)` no `Empurrao.DoSoco`, uns 30% com BP parelho (`--kbteste`, familia 7) --,
	/// mas o arremesso que SAI e o mesmo: o corpo voa **448 a 576 px em 0,7 a 0,9 s**, e mais ainda contra
	/// quem e mais forte. Depois do voo o inimigo
	/// esta a DEZESSEIS tiles -- fora dos cinco do arranque, fora dos 40 px do soco. Sobrava andar de
	/// volta enquanto o outro recarregava.
	///
	/// O DM nao tinha esse buraco por duas razoes, e esta e a primeira: la o arranque alcanca 15 tiles.
	/// A segunda e o **reencaixe** (`attack cmn.dm:219-222`: depois do teleporte de zanzo, `if(M.target
	/// == src) M.Move(get_step(src,src.dir))` -- ele cola o alvo de volta ao lado dele), e essa NAO foi
	/// portada de proposito: mover o corpo de quem apanhou pra perto de quem bate e o oposto do que o
	/// arremesso acabou de fazer, e daria dois sistemas empurrando o mesmo corpo em sentidos opostos.
	///
	/// SO NO ARRANQUE LONGO (SHIFT + ESPACO). O passo curto continua sendo passo curto: o dono ja
	/// reclamou uma vez de investida grande demais ("achei a distancia minima pro tp pro soco mt
	/// grande"), e um soco leve que atravessa quinze tiles seria exatamente isso de volta.
	/// ================================================================================================
	/// </summary>
	private const float AlcanceDoDashMarcado = 480f;

	/// <summary>
	/// ALCANCE DO ARRANQUE SEM CORRIDA (so ESPACO), em pixels. Dois tiles e meio.
	///
	/// Socar alguem que esta a um passo nao deveria ser um soco no ar: o personagem da o passo
	/// e acerta. Curto de proposito -- e ajuste de posicao, nao investida.
	/// </summary>
	private const float AlcanceDoPasso = 80f;

	/// <summary>
	/// ONDE O ARRANQUE PARA: distancia final do alvo, em pixels. Um TILE.
	///
	/// E a mesma distancia que dois mobs vizinhos tinham no BYOND (turfs adjacentes) e cabe
	/// dentro do alcance do soco. Parar mais perto poe um sprite DENTRO do outro -- os dois
	/// tem 32 px de largura, e a tela vira dois bonecos empilhados.
	/// </summary>
	private const float DistanciaDeParada = 32f;

	/// <summary>
	/// QUANTO A INVESTIDA PRECISA ANDAR pra valer a pena existir. MEIO tile.
	///
	/// Comecou em um tile (o pedido original) e o dono jogou: "achei a distancia minima pro tp pro
	/// soco mt grande, coloque a metade da atual". Meio tile ainda mata a investida de 8 px que era
	/// o defeito -- rasgo, som e miragem por um passo que ninguem via -- sem exigir que o alvo esteja
	/// longe pra o personagem arrancar.
	///
	/// E deslocamento, nao distancia ate o alvo: o arranque para a <see cref="DistanciaDeParada"/>
	/// do outro, entao o que ele efetivamente anda e `dist - 32`. Sem este piso, estar a 40 px do
	/// alvo disparava uma investida de 8 px -- com rasgo, som e miragem por um passo que ninguem viu.
	/// </summary>
	private const float DeslocamentoMinimo = 16f;

	/// <summary>Fracao do Ki maximo que cada arranque custa (`15 * BaseDrain` no original).</summary>
	private const double CustoDashKi = 0.05;

	/// <summary>
	/// Espera minima entre dois arranques, em milissegundos.
	///
	/// No original a trava equivalente e o `post_attack`, que sai com `prob(35)` por volta de
	/// laco -- media de 1/0,35 = 2,86 voltas, ou ~480 ms. 500 e o numero mais proximo disso
	/// que nao depende de sorteio.
	/// </summary>
	private const long RecargaDashMs = 500;

	/// <summary>
	/// ============================ O EIXO DA CURA DESTA RACA, TIRADO DO GENOMA ============================
	/// Isto era uma lista de quatro nomes cravada no codigo
	/// (`raca is "Namekian" or "Majin" or "BioAndroid" or "Shapeshifter"`), e ela **errava nos dois
	/// sentidos** contra o `assign_regen()` do DM:
	///
	///   * **Namekuseijin** estava DENTRO -- mas o rework do original lhe da `DeathRegen = 0` num
	///     `return` proprio (`Genetic_Datum.dm:253-258`), ou seja perder um nucleo o MATA. Quem
	///     devolve membro pra ele e a skill ATIVA, e o comentario do DM diz isso com todas as letras;
	///   * **Shapeshifter** estava DENTRO -- `Regeneration = 2` -> `DeathRegen = 0`;
	///   * **Kai, Meta, Tsujin e Yardrat** estavam FORA -- os quatro tem `Regeneration = 10` ->
	///     `DeathRegen = 1` -> `canheallopped`.
	///
	/// E a lista nao dizia nada sobre a pergunta que o dono fez, que e OUTRA: quem cura EM COMBATE.
	/// Essa e o `fastRegen`, e ela tem um corte proprio (`Regeneration >= 5`). Com o perfil saindo do
	/// `races.json` -- que e o `misc_stats["Regeneration"]` extraido do DM -- as duas perguntas param
	/// de ser uma lista pra manter e passam a ser o dado.
	///
	/// **RACA SEM PROTO CAI NO COMUM** (Humano, `Regeneration = 1`): sem cura em combate, sem membro
	/// de volta. E o default certo -- errar pro lado do privilegio daria regeneracao de Majin a
	/// qualquer corpo que o `races.json` nao conheca.
	/// ================================================================================================
	/// </summary>
	private PerfilDeRegen EixoDeRegen(string raca, Jandirus.Core.Stats.Fighter? ficha = null)
	{
		// (v0.3.0) O BIO-ANDROIDE REGENERA COMO A DOADORA QUE MAIS REGENERA -- e sozinho, como o comum: o dono (2026-10-15),
		// *"regeneracao e semi imortalidade se tiver majin"* e *"bio androide sozinho N tem nada"*. Ver `SangueDoBio`.
		if (ficha != null && Jandirus.Core.Races.BioAndroids.EhBio(raca) && !Jandirus.Core.Races.SangueDoBio.BioComOsPassivosDeAntesDeTeste)
		{
			(string doSangue, double regDoSangue) = Jandirus.Core.Races.SangueDoBio.RegeneracaoDoBio(ficha, RegeneracaoDaRaca);
			// (2026-10-23) A PERGUNTA DA MORTE VEM JUNTO COM A REGENERACAO: o bio que herdou a do Kai morre como o Kai -- o dono, nas sobras
			// do dia: *"O bio com sangue Kai tambem morre"* (no empate com Yardrat, Meta ou Tsujin, todos 10, fica o Kai --
			// `SangueDoBio.RegeneracaoDoBio`). Com sangue Majin a regeneracao e a do Majin (100), e manda a semi-imortalidade dele. Ver
			// `PerfilDeRegen.MorreComoComum`.
			return PerfilDeRegen.De(doSangue, regDoSangue + ficha.RegenerationDeSkill).DoCorpo(BioKaiEmComaDeTeste ? raca : doSangue);
		}
		double reg = RegeneracaoDaRaca(raca);
		// A PARTE DAS SKILLS SOMA POR CIMA DA RACA -- `genome.add_to_stat("Regeneration", 10)` da
		// Doll Regeneration (spirit-doll.dm:33), `5` da Regenerate (alien.dm:65), `1` da Grace de
		// Ricardo (Bodybuilding.dm:254). O `assign_regen()` do DM relê o genoma inteiro; aqui o
		// `AplicarEfeitos` chama isto de novo e reescreve o perfil do corpo.
		if (ficha != null) reg += ficha.RegenerationDeSkill;
		// (2026-10-23) E O CORPO DESTA RACA: o Kai refaz membro e MORRE como todo mundo -- o dono: *"Toda a raca Kai morre normal"*. Toda
		// porta que monta um corpo passa por aqui (o `PrepararCombate`, a skill que muda a regen, a posse do Neo Tuffle, o corpo largado
		// do transe), e toda porta da morte le o mesmo `Body.RegeneraDecepado`. Ver `PerfilDeRegen.MorreComoComum`.
		return PerfilDeRegen.De(raca, reg).DoCorpo(raca);
	}

	/// <summary>
	/// DEFEITO INJETADO (bancada `--v030teste`, familia M): o bio-androide volta a responder a pergunta da morte pela raca gravada
	/// (BioAndroid), e o que herdou o sangue Kai cai em coma -- a r1 de 2026-10-23, antes da decisao do dono. Lido pelo
	/// <see cref="EixoDeRegen"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool BioKaiEmComaDeTeste;

	/// <summary>
	/// O `misc_stats["Regeneration"]` DO PROTO DESTA RACA (o `races.json`); 1 quando ela nao tem proto. O Half-Saiyan nao tem
	/// proto proprio -- o corpo vem do Saiyajin (<see cref="Jandirus.Core.Races.RaceCatalog.ProtoDoCorpo"/>). Mesma ponte do `Birth.Nascer`.
	/// </summary>
	private double RegeneracaoDaRaca(string raca) =>
		_racas?.Get(raca == "Halfbreed" ? "Saiyan" : raca)?.MiscStat("Regeneration") ?? 1;

	/// <summary>
	/// Quem nasce com rabo. Saiyajin puro e mesticos.
	///
	/// DESVIO CONSCIENTE: no original SO o Saiyajin puro recebia o rabo, e nao por decisao de
	/// desenho -- a rede de seguranca que garantia o membro testava `Race == "Saiyan"` e o
	/// genoma de Half-Saiyan e IRMAO, nao subtipo, do de Saiyan. Ou seja, o mestico ficava
	/// sem rabo por acidente de tipo. Gohan tinha rabo; aqui o mestico tambem tem.
	/// </summary>
	private static bool TemRabo(string raca) => raca is "Saiyan" or "Halfbreed";

	/// <summary>Monta o corpo de quem acabou de entrar, e devolve a vida ao estado salvo.</summary>
	// NAO E `static`: ele instala o gancho de negar morte, que precisa da instancia do servidor
	// (a explosao varre a zona e manda efeito). Ver `CombatState.NegarMorte`.
	private void PrepararCombate(ServerPlayer pl, CharacterSave? save)
	{
		pl.Combate = new CombatState(pl.Ficha, TemRabo(pl.Race), EixoDeRegen(pl.Race, pl.Ficha));

		// QUEM PODE BARRAR A MORTE DESTE CORPO. Instalado UMA vez, aqui, porque `Morrer()` e a porta
		// unica -- ver `CombatState.NegarMorte`. Sao DOIS agora, e a ORDEM E A DO DM:
		//
		//   1. o BIO-ANDROIDE despertando o SSJ2 -- `Death.dm:10-12`, o **primeiro** `if` do `Death()`,
		//      antes de tudo. Ele nao e um seguro: e a unica forma de aquela transformacao existir,
		//      acontece **uma vez na vida** e exige a forma perfeita + SSJ1 dominado + poder. Perder
		//      essa chance porque uma aura negou o golpe antes seria perde-la pra sempre;
		//   2. a AURA OF DESTRUCTION (`ue_deathsave_try`), que e o seguro de verdade e se gasta.
		//
		// `||` E CURTO-CIRCUITO, e e por isso que a ordem basta: quem despertou o SSJ2 nao chega a
		// gastar a aura, e quem nao e bio cai direto no segundo como sempre caiu.
		// (v0.4.0) E AS RACIAIS POR ULTIMO: o Sheer Willpower e a Legendary Resurrection (`GameServer.Passivas.NegarMorteRacial`).
		// (2026-10-17) E O NUCLEO DO BIO-ANDROIDE, o ultimo de todos (o adendo do dono: a volta do Majin vem antes -- e ela ja e antes do `Morrer`).
		// (2026-10-18) E O CHEFE COM FORMA POR VIR, ANTES DE TODOS: o golpe que o mataria vira a transformacao -- ver `NegarMorteDoChefe`.
		// (2026-11-26, o pedido 257) E O MODO DEUS DO ADMIN, na frente de todos: a morte que passa pelo seguro e negada sem gastar nada de ninguem.
		pl.Combate.NegarMorte = _ => pl.ModoDeus || NegarMorteDoChefe(pl) || DespertarSsj2DoBio(pl) || TentarNegarMorte(pl) || NegarMorteRacial(pl)
													   || NegarMortePeloNucleo(pl);

		// E QUEM OUVE A MORTE QUE ACONTECEU -- o outro lado da mesma porta. E ele que marca o prazo
		// do cadaver e, no fim dele, a viagem pro Outro Mundo. Ver `GameServer.Alem.cs`.
		pl.Combate.AoMorrer = _ => AMorteAconteceu(pl);
		// O FANTASMA (ver `CombatState.MortoDePe`): de pe no Outro Mundo ele soca, apanha e, se cair
		// de vez, volta curado pra mesa do Enma em coma (`Death.dm:113-118`).
		pl.Combate.MortoDePe = _ => pl.MortoDePe;
		pl.Combate.AoMorrerDeNovo = _ => MorrerDeNovoNoAlem(pl);
		// O MAJIN QUE SE DESFAZ (dono, 2026-10-15): fora do ki, o golpe que o mataria o desfaz em pedacos por 30 s -- ver
		// `CombatState.Desfeito` e `GameServer.MajinDesfeito.cs`.
		// (2026-12-10, o pedido 374) MENOS O CORPO MORTO -- o dono: *"Todo corpo Majin"*, e *"me referi ao corpo quando falei morto"*.
		// Sao dois corpos, um corte pra cada:
		//   * o CADAVER deixado (`ECadaver`), deitado ou DE PE (o de quem nao e chefe nasce de pe no alem). Ele nao se refaz (fora do
		//     `_players`, o tique que levanta quem esta em pedacos nao o alcanca): desfeito, ficava intocavel pra sempre;
		//   * o corpo morto DEITADO dos 2 s, antes do dreno do NPC ou da viagem do jogador (`EhCadaver`): o Kid Boo recem-morto no
		//     Ceu (o `ChefeQueNaoViraFantasma` o deita) e o Majin morto na Terra. Ele tambem apanha (o `AlvoNaFrente` o devolve), e
		//     desfeito soltava o "se desfaz em pedacos" pra quem estava perto -- e o jogador chegava em pedacos ao Outro Mundo.
		// Sem o desfazer, o golpe que zera o nucleo cai no coma de quem refaz membro (`QuandoONucleoCede`), que nao cura nada, e o
		// cadaver e moido ate o `TickDosCadaveres` o tirar. O vivo e o fantasma de pe seguem se desfazendo (*"Fantasma pode manter"*).
		pl.Combate.SeDesfazAoMorrer = _ => !pl.ECadaver && !EhCadaver(pl) && CorpoDeMajin(pl);
		pl.Combate.AoSeDesfazer = _ => OMajinSeDesfez(pl);

		// E QUEM OUVE O MEMBRO QUE CAIU -- o `SpawnLop()` do original, instalado UMA vez e valendo pra
		// todo funil de dano letal deste corpo (soco, raio, explosao, dano direto, calor da estrela,
		// Kaio-ken que estoura). E ele que poe a peca no chao da zona e a guarda pelos 600 s do DM.
		// Ver `GameServer.Pecas.cs` e `CombatState.AoDecepar`.
		// (e a frase do chat no instante da perda: `AnunciarMembroPerdido`, `GameServer.Membros.cs`)
		// (e a marca do RABO QUE NAO VOLTA, antes de tudo: `MarcarORaboPerdido`, logo abaixo do `AjustarGanhoDoRabo`)
		pl.Combate.RaboProtegido = pl.RaboProtegidoPorSsj4;
		pl.Combate.AoDecepar = (_, caiu) => { MarcarORaboPerdido(pl, caiu); SoltarPecas(pl, caiu); AnunciarMembroPerdido(pl, caiu); };

		// E QUEM RESPONDE "COM QUE RITMO A RECARGA DO SOCO ESCORRE?" -- sem os dois bracos, a meio ritmo
		// (`movement handler.dm:167`). So pro corpo que o DONO dirige: ver `GameServer.Membros.cs`.
		pl.Combate.RitmoDaRecarga = () => RitmoDaRecargaDe(pl);

		// E QUEM RESPONDE "ESTE CORPO ESTA EM CINEMATICA AGORA?" -- o escudo da transformacao.
		//
		// **A RESPOSTA JA EXISTIA E E ESTA.** `EmCena` (`GameServer.Formas.cs`) le o `CenaSegundos`,
		// que o `MarcarCena` escreve dentro do `AnunciarForma` -- o funil unico de toda troca de forma
		// -- e que o `TickDaForma` abate. Escrever um segundo "estou transformando" aqui seria criar
		// duas verdades que divergem no dia em que alguem mexer numa: o portao de MOVIMENTO da cena ja
		// pergunta a esta, e o dreno de Ki, a regeneracao e o custo do voo tambem.
		//
		// **DERIVADO, NAO GUARDADO**, e e o item que o dono cobrou: a imunidade morre junto com a
		// cinematica em TODO jeito de ela acabar -- o prazo vencendo, o nocaute no meio dela (que
		// reverte a forma e remarca a cena da base em ZERO), a morte, ou a volta pra base. Nao ha bit
		// pra apagar, entao nao ha bit pra esquecer.
		//
		// **INSTALADO AQUI VALE PRO NPC IGUAL**: `PorNoMundo` monta corpo sem dono por este mesmo
		// `PrepararCombate`. Nao ha crivo por tipo de corpo em lugar nenhum desta regra.
		pl.Combate.EmCinematica = () => EmCena(pl);
		pl.Combate.ProtecaoDaNave422 = () => Assiste422(pl) || SoExcesso422(pl);

		// (2026-10-19) E QUEM RESPONDE "ESTE CORPO ESTA AO LEME DE UMA NAVE?" -- o casco blinda quem pilota. A resposta e o `PilotoId` das
		// naves (`CascoIsola`), derivada como a de cima: largar o leme derruba o escudo sem linha pra lembrar. Ver `GameServer.Leme.cs`.
		pl.Combate.AoLeme = () => !LemeApanhaDeTeste && CascoIsola(pl);

		// (2026-11-26, o pedido 257) E QUEM RESPONDE "ESTE CORPO ESTA NO MODO DEUS?" -- o `/god` do admin. Ver `CombatState.ModoDeus`.
		pl.Combate.ModoDeus = () => pl.ModoDeus;

		// (2026-10-26) E QUEM RESPONDE "ESTE CORPO ESTA NA ZONA SEGURA DO BERCO?" -- derivada como as de cima. Ver `NaZonaSegura`.
		pl.Combate.NaZonaSegura = () => NaZonaSegura(pl);

		// (2026-10-27, o pedido 129) E QUEM RESPONDE "ESTE CORPO APANHA DAQUELE?" -- o lutador da vez no torneio so apanha do adversario, e o
		// jogador de fora passa sem efeito. Ver `ForaDaLutaDoTorneio` (`GameServer.Torneio.cs`).
		pl.Combate.BarraQuemBate = atacante => ForaDaLutaDoTorneio(pl, atacante);

		// E QUEM RESPONDE "ESTE CORPO ESTA SENDO ARREMESSADO AGORA?" -- o `canfight -= 1` do efeito de
		// knockback do DM (`Movement Effects.dm:40`), lido pelo `testAttack()` (`attack_bck.dm:175`).
		//
		// A RESPOSTA JA EXISTIA E E ESTA: `TiquesDeVoo` e escrito so pelo `Arremessar` e abatido so pelo
		// `TickDoEmpurrao` -- o mesmo campo que ja deita o corpo (`ServerPlayer.Deitado`) e que ja faz o
		// cliente parar de integrar input. Ver `CombatState.SendoArremessado`.
		pl.Combate.SendoArremessado = () => pl.TiquesDeVoo > 0;

		// A vida dos membros PERSISTE entre sessoes: deslogar com o braco quebrado nao cura.
		// (Deslogar com o corpo DECEPADO tambem nao -- isso e coisa de regeneracao ou de morte.)
		if (save?.Membros is { Count: > 0 })
			foreach (BodyPart p in pl.Combate.Corpo.Partes)
				if (save.Membros.TryGetValue(p.Nome, out double[]? v) && v.Length >= 2)
				{
					p.Vida = Math.Clamp(v[0], 0, p.VidaMax);
					p.Decepado = v[1] > 0.5;
					p.Perdido = v.Length >= 3 && v[2] > 0.5;   // o save de antes de 2026-10-12 tem dois numeros: nada perdido de vez
					// (2026-10-15) o quarto numero e a ferida que falta fechar; o save de antes nao o tem: o perdido de antes ja cicatrizou
					p.FeridaAberta = v.Length >= 4 ? Math.Max(0, v[3]) : 0;
				}

		// O RABO PRESO E DE UM APERTO, e nenhum aperto atravessa o logout: quem entra, entra com o poder inteiro.
		pl.Ficha.raboPresoMod = 1;

		// OS PESOS VESTIDOS NAO PASSAM DO MAXIMO PAGO (dono, 2026-10-12): o personagem de antes vestia ate o dobro do
		// limite do corpo de graca, e volta com o que os pesos dele aguentam hoje -- 50 kg, ate ele melhorar. (2026-10-18) O maximo e o
		// do peso VESTIDO (`Fighter.pesoVestido`).
		pl.Ficha.Weighted = Math.Min(pl.Ficha.Weighted, TetoDePeso(pl.Ficha, pl.Ficha.pesoVestido));

		pl.Combate.SincronizarVida();
		AjustarGanhoDoRabo(pl);

		// ============================ QUEM LOGA MORTO REARMA O RELOGIO ONDE PAROU ============================
		// O gancho `AoMorrer` nao dispara aqui: esta pessoa nao morreu agora, ela ja estava morta
		// quando o save foi gravado. O prazo tem que ser rearmado a mao, e **qual** prazo sai do
		// LUGAR onde ela acordou -- que e a mesma pergunta que o `PassoDaMorte` faz.
		//
		// Deslogar no Outro Mundo e voltar la e o comportamento do DM (`SpawnPoints.dm:170-171`: quem
		// entra morto cai no checkpoint do alem, nao no berco), e ele sai de graca porque o save
		// guarda a zona. O que faltava era o cronometro: sem esta linha o morto logaria com relogio
		// zerado e viajaria (ou renasceria) no primeiro tique.
		// ================================================================================================
		if (pl.Ficha.dead)
		{
			// ============================ UM PALPITE SO, ALIMENTANDO AS DUAS COISAS ============================
			// O prazo e a AUREOLA respondem a mesma pergunta ("em que etapa da morte esta este corpo?"),
			// e aqui -- e SO aqui -- ela e respondida pelo lugar onde a pessoa acordou, porque nao ha
			// viagem em curso pra observar: o save guarda a zona e nao a etapa.
			//
			// **A AUREOLA NAO PODE SER UM SEGUNDO PALPITE.** Ela sai do MESMO ternario: quem deslogou no
			// alem ja tinha viajado e volta com aureola; quem deslogou caido no mundo dos vivos ainda e
			// o cadaver, e volta sem. No dia em que o `KeepsBody` for portado (o morto que ANDA no mundo
			// dos vivos, `OtherworldRankSkills.dm:195-202`), e esta linha que fica errada -- e ela erra
			// as duas coisas juntas, entao conserta-la conserta as duas. Ver `Alem.TemAureola`.
			// ==============================================================================================
			_ = EsperaRestante417(pl.Alma417, NowMs());
			bool jaViajou = JaViajouAoEntrar(pl);
			pl.MorteJaViajou = jaViajou;
			// Quem loga ja no Outro Mundo NAO ganha prazo nenhum (nao ha volta automatica -- ver
			// `Alem.TipoDoEnma`); quem loga caido no mundo dos vivos ainda tem os 15 s ate subir.
			pl.RelogioDaMorte = jaViajou ? long.MaxValue : NowMs() + Alem.MsNoChao;

			// ============================ O CADAVER PARA AQUI; O FANTASMA SEGUE PRO NOCAUTE DE BAIXO ============================
			// (2026-10-23) o dono: *"as vezes personagens ficam caidos pra sempre, mesmo 100% bem de vida"* -- *"era player"*. O
			// fantasma de pe apanha e cai como um vivo (o soco; e a "morte de novo" do Outro Mundo, que cura e deixa 2 s de coma), e
			// o save o grava caido: o salvamento de 2 em 2 minutos, ou o `Drop` de quem sai do jogo no chao. Este `return` vinha
			// ANTES do nocaute de baixo, entao ele voltava com o `KO` da ficha e sem relogio nenhum -- e o `CombatState.Tick` nunca
			// o erguia, nem com a vida cheia (o fantasma regenera), nem relogando de novo. O `OnLogin` do DM tambem nao olha `dead`
			// (`Login.dm:248-250`). O CADAVER nao passa: o `Morrer` apaga o `KO`, e o que ele tem e o relogio da viagem.
			// =====================================================================================================================
			if (!jaViajou || FantasmaCaidoSemRelogioDeTeste) return;
		}

		// NOCAUTE NAO ATRAVESSA O LOGOUT DE GRACA. O `KO` mora na ficha (que e salva) mas o
		// cronometro que faz levantar mora no estado de combate (que nao e) -- entrar com
		// KO=true e cronometro zerado deixaria o personagem no chao PARA SEMPRE. Quem volta
		// caido recomeca a contagem; quem volta com um nucleo abaixo do limiar cai de novo.
		//
		// E O TIPO DO NOCAUTE SAI DO CORPO, e nao de um palpite: quem volta com um nucleo abaixo da
		// linha esta no COMA de `Injuries.dm:283` e levanta quando o nucleo subir; quem volta so com
		// a bandeira `KO` ligada (o nucleo ja sarou offline) tem um nocaute cronometrado comum. Ver
		// `CombatState.NocautePorVital`.
		//
		// (2026-10-23) E O CRONOMETRADO E O DO DM, 10 s: o `OnLogin` faz `KO = 0; KO(10, 1)` (`Login.dm:248-250`, e o `KO()`
		// agenda o `Un_KO` em `10*KOtimer` decisegundos). Esta linha nasceu quando o teto do nocaute era 12 s e o herdou ao
		// virar os 225 s do coma -- quem saia do jogo caido voltava quase quatro minutos no chao com a vida cheia. O dono
		// escolheu os 10 s, pro vivo e pro fantasma. O coma por nucleo continua no teto: quem o ergue e a cura.
		RearmarONocaute(pl);
	}

	/// <summary>
	/// QUEM SAI DO DISCO CAIDO RECOMECA A CONTAGEM -- o fim do <see cref="PrepararCombate"/>, com o porque de cada prazo la. (2026-12-24, o pedido
	/// 483) Tambem na copia do hospedeiro permanente (<see cref="RetomarOHospedeiro"/>), que tem ficha e corpo de luta dela: quem saia do jogo
	/// nocauteado dentro dela voltava caido e nunca mais levantava.
	/// </summary>
	private void RearmarONocaute(ServerPlayer pl)
	{
		bool porVital = pl.Combate.Corpo.DeveNocautear();
		if (pl.Ficha.KO || porVital)
			pl.Combate.Nocautear(porVital || NocauteDoLoginNoTetoDeTeste ? MeleeResolver.TetoDoNocaute : SegundosDoNocauteDoLogin, porVital);
	}

	/// <summary>
	/// QUANTO FICA NO CHAO QUEM VOLTA CAIDO SO PELA BANDEIRA (o nucleo ja sarou): o `KO(10, 1)` do `OnLogin` do DM
	/// (`Login.dm:248-250`). Ver o fim do <see cref="PrepararCombate"/>.
	/// </summary>
	private const double SegundosDoNocauteDoLogin = 10;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--alemteste`, familia 9d): o login do morto volta a sair antes do nocaute, como o do cadaver
	/// -- o fantasma gravado caido volta sem relogio e fica no chao pra sempre. Lido pela propria linha do conserto, no
	/// <see cref="PrepararCombate"/>. Falso em jogo, sempre.
	/// </summary>
	internal bool FantasmaCaidoSemRelogioDeTeste;

	/// <summary>
	/// DEFEITO INJETADO (bancada `--alemteste`, familia 9d): quem volta caido so pela bandeira volta a ficar o teto do nocaute
	/// (225 s) no chao, e nao os 10 s do `OnLogin` do DM. Lido pela propria linha do conserto, no <see cref="PrepararCombate"/>.
	/// Falso em jogo, sempre.
	/// </summary>
	internal bool NocauteDoLoginNoTetoDeTeste;

	/// <summary>
	/// O RABO NO RITMO DE TREINO. Com rabo, o Saiyajin ganha METADE (`tailgain = 0.5`); sem
	/// ele, 1,25 -- ou seja, perder o rabo faz treinar 2,5x mais rapido.
	///
	/// E do original (`statsaiyan.dm:267-290`) e nao e detalhe: e o motivo mecanico de o rabo
	/// ser uma escolha e nao so um enfeite. Quem tem rabo tem Oozaru e cresce devagar; quem
	/// perde, cresce rapido e nunca mais vira macaco.
	/// </summary>
	private static void AjustarGanhoDoRabo(ServerPlayer pl)
	{
		BodyPart? rabo = pl.Combate.Corpo.Achar("Rabo");
		if (rabo == null) { pl.Ficha.tailgain = 1; return; }   // raca sem rabo: neutro
		pl.Ficha.tailgain = rabo.Decepado ? 1.25 : 0.5;
	}

	/// <summary>
	/// O RABO CAIU -- E PRA SEMPRE? Regra do dono (2026-10-12), em `Core/Races/RaboDoSaiyajin.cs`: o Saiyajin que
	/// nao e Primal e ja passou de 20 mil de poder de base nao refaz o rabo, nem no tanque. A marca vai no proprio
	/// membro (`BodyPart.Perdido`) e as portas de devolver membro a respeitam; o ritmo de treino sem rabo
	/// (`tailgain` 1,25) quem acerta e o `AjustarGanhoDoRabo`, como em toda perda.
	/// </summary>
	private void MarcarORaboPerdido(ServerPlayer pl, List<BodyPart> caiu)
	{
		if (caiu.Find(p => p.Nome == Jandirus.Core.Races.RaboDoSaiyajin.Membro) is not { } rabo) return;
		if (!Jandirus.Core.Races.RaboDoSaiyajin.PerdaEhDefinitiva(pl.Ficha)) return;
		rabo.Perdido = true;
		rabo.FeridaAberta = Jandirus.Core.Races.RaboDoSaiyajin.SegundosDaFerida;   // (2026-10-15) o toco fecha em dez minutos
		AjustarGanhoDoRabo(pl);
		AvisarSePessoa(pl, Jandirus.Core.Races.RaboDoSaiyajin.AvisoDaPerda);
	}

	/// <summary>Fotografa o corpo pro savefile: vida e "esta decepado" por membro.</summary>
	public static Dictionary<string, double[]> FotografarCorpo(CombatState c)
	{
		var d = new Dictionary<string, double[]>(c.Corpo.Partes.Count);
		foreach (BodyPart p in c.Corpo.Partes) d[p.Nome] = [p.Vida, p.Decepado ? 1 : 0, p.Perdido ? 1 : 0, p.FeridaAberta];
		return d;
	}

	// =====================================================================
	// O GOLPE
	// =====================================================================
	/// <summary>
	/// **O KI DE UM SOCO** (`Cansaco.KiDoSoco`: 0,4% do tanque no leve, o triplo no pesado). Nunca recusa o golpe --
	/// sem Ki o soco sai, fraco: o poder expresso ja cai com o tanque (`kiratio` no `PowerLevel`).
	///
	/// SO O CORPO QUE NAO E NPC DO MUNDO PAGA: o habitante e o vilao nao sabem parar pra carregar (a IA que controla
	/// o corpo de um jogador -- o Oozaru, a furia -- soca com o Ki dele, e paga).
	/// </summary>
	private void CobrarOKiDoSoco(ServerPlayer a, double pesoDoGolpe)
	{
		if (Cansaco.SocoDeGracaDeTeste || EhNpcDoMundo(a)) return;
		a.Ficha.Ki = Math.Max(0, a.Ficha.Ki - Cansaco.KiDoSoco(a.Ficha, pesoDoGolpe));
	}

	/// <summary>DEFEITO INJETADO (`--naoletalteste`): o habitante revida no golpe de sempre, desligado -- o jogo de antes de 2026-10-26. Falso em jogo, sempre.</summary>
	internal static bool RevideNaoLetalDeTeste;

	private void Atacar(ServerPlayer a, Protocol.Golpe golpe)
	{
		CombatState ca = a.Combate;
		if (!ca.PodeAtacar()) { ExplicarPorQueNaoSai(a); return; }   // morto, caido, atordoado, arremessado ou em recarga
		// A AREA DE ESPERA DO TORNEIO (`canfight = 0` do `apply_hold`): quem aguarda a vez nao bate.
		if (PresoNoTorneio(a.Id)) { Avisar(a, "voce esta na area de espera do torneio: sem golpes ate a sua vez."); return; }
		// O REGENERADOR SEGURA O PACIENTE -- o `!inregen` do portao do soco (`attack cmn.dm:98`): cada pulso
		// que cura prende os golpes por um segundo (`Regenerador.SegundosSemGolpear`). Quem quer brigar sai
		// do tanque -- ou o desliga.
		if (NowMs() < a.NoTanqueAte) { Avisar(a, "o regenerador está trabalhando em você: sem golpes até o pulso passar."); return; }
		// (2026-10-26) NA ZONA SEGURA DO BERCO NINGUEM LUTA (o pedido 82) -- ver `NaZonaSegura`.
		if (NaZonaSegura(a)) { Avisar(a, FraseDaZonaSegura); return; }

		// ============================ COM ALGUEM NA MAO, O SOCO VIRA ESTRANGULAMENTO ============================
		// `attack_bck.dm:43-57`: no original o `Attack()` com um `grabbee` de pe **nao soca** -- ele
		// alterna o afogamento. E o que da conteudo ao "segurar": sem isso, o modo 1 do agarrao seria
		// so uma sala de espera ate arremessar.
		//
		// AQUI NO TOPO porque e onde ele esta la, e porque tudo o que vem abaixo (a virada pro alvo
		// marcado, a investida, a recarga, o consumo do combo) e do SOCO, e este gesto nao e um soco.
		// Ver `GameServer.Agarrao.cs`.
		// ====================================================================================================
		if (EstrangularEmVezDeSocar(a)) return;

		// ============================ ALVO MARCADO MANDA VIRAR -- E ESTE E O UNICO LUGAR ============================
		// E o que faz "seus ataques serem focados nele" valer mesmo com o alvo pelas costas: o
		// personagem se volta pra ele ANTES de arrancar. Sem isso, marcar alguem atras de voce e
		// apertar espaco daria um soco no ar na direcao errada.
		//
		// **ESTA LINHA E A REGRA DO "NINGUEM SOCA DE COSTAS", E ELA VALE PROS DOIS LADOS.** O DM nao
		// EXIGE encarar pra bater -- ele CORRIGE, e a correcao mora DENTRO do ataque
		// (`commonAttackProcs`, `attack cmn.dm:158`: `dir = get_dir(loc,M.loc)`). O caminho do GOLPE
		// nao tem recusa nenhuma; o caminho do PASSO tem sete (`PodeMexerOCorpo`). Pendurar a virada
		// no passo -- que foi o que o port fez primeiro, com o `Comando.Olhar` -- deixa de fora
		// justamente quem esta paralisado, enraizado por Ki ou prensado pela gravidade: estados que
		// recusam o passo e NAO recusam o soco (`CombatState.PodeAtacar()`).
		//
		// A IA nao tinha um segundo caminho: ela passou a MARCAR quem esta enfrentando (o `target`
		// do DM), no `Cerebro.Montar`, e cai nesta mesma linha. Nao ha `if` de NPC aqui e nao ha
		// virada escrita no atuador da IA -- se um dia esta regra mudar, muda pros dois de uma vez.
		//
		// O JOGADOR NAO GANHOU NEM PERDEU NADA: quem nao marca ninguem continua socando pra onde
		// esta olhando, e continua podendo socar o ar de costas pro inimigo -- que e o comportamento
		// do DM (o `turn_towards` do `compileRangeMobList`, `CombatMovement.dm:3`, esta morto no
		// original: `!target in L` e lido como `(!target) in L`, que e sempre falso).
		// =========================================================================================================
		// ============================ MENOS COM UM RAIO NA MAO -- O `turnlock` DO ORIGINAL ============================
		// Nao e uma segunda regra de virar: e a UNICA regra de virar, com a unica recusa que ela ainda
		// nao tinha. Todas as outras ja moram no `PodeMexerOCorpo`, e por ele o corpo enraizado por Ki
		// ja nao gira pelo teclado nem pelo atuador da IA -- o `Input` e o `PassoDaIa` recusam o pacote
		// INTEIRO (olhar junto com passo) antes de escrever `Facing`. O caminho do GOLPE e o unico que
		// passa por fora, porque ele "nao tem recusa nenhuma" (o paragrafo acima explica por que).
		//
		// O DM tem a trava com todas as letras -- `turnlock = 1` durante o `beamturndelay`
		// (`beams.dm:75-78`), lido pelas oito linhas `if(!turnlock) src.dir = ...` do
		// `keybind enabler.dm:15-43`, com o comentario do proprio jogo: *"keeps you from spinning in
		// circles with a beam going"*.
		//
		// ---- E AQUI ELA E MAIS DURA QUE LA, POR UMA DIFERENCA REAL DO PORTE ----
		// No original o raio SE REAPONTA: `A.dir = src.dir` e reescrito a cada ciclo do `ShootBeam`
		// (`beams.dm:136`), entao virar o corpo vira o feixe junto e os dois nunca discordam -- a trava
		// de la so encarece o giro (`round(Eactspeed,1)/2` tiques), nao o proibe. Neste port o `Rumo`
		// do projetil e cravado UMA vez no `Disparar` e nunca reescrito: um giro no meio do raio poria
		// a pose apontando pra um lado e o feixe saindo pro outro.
		//
		// Ou seja a trava e o que faz "a pose vira pra direcao do tiro" ser verdade **de graca**: com
		// ela, `Facing` continua sendo a direcao com que o `Disparar` mirou, e a maquina de direcao que
		// ja existe desenha o `blast_<dir>` certo sem nenhum campo de direcao no fio.
		// ==========================================================================================================
		if (!EnraizadoPorKi(a.Id) && Marcado(a) is { } mira)
			a.Facing = MoveRules.FacingFrom(mira.Pos - a.Pos, a.Facing);

		// APROXIMAR VEM ANTES DE SOCAR, e e assim no original: o `Attack()` fecha a distancia e
		// SO ENTAO chama o `MeleeAttack`. E o que faz o combate parecer Dragon Ball em vez de
		// dois bonecos se cutucando -- voce aponta pra alguem e o personagem VAI.
		bool investiu = Aproximar(a, longo: golpe == Protocol.Golpe.Pesado);

		// A IMAGEM REMANESCENTE nasce AQUI, junto da investida, e nao no relato do golpe: ela
		// marca o lugar de ONDE o corpo saiu. Decidida uma vez e carregada nos dois anuncios
		// (acertou e errou) -- errar uma investida deixa vulto igual, porque o vulto e do
		// deslocamento e nao do soco.
		// SO HA MIRAGEM SE HOUVE DESLOCAMENTO. O dono viu o contrario: "se eu usar shift + espaco
		// mesmo sem ninguem perto e eu tenho after image, eu crio uma miragem no meu lugar mesmo
		// nao me movendo". O vulto e do Zanzoken -- do corpo que saiu rapido demais pra vista
		// acompanhar --, entao sem deslocamento nao ha nada que a vista tenha perdido.
		bool zanzo = investiu && UsaAMiragem(a);

		// A MIRAGEM VIAJA COM A ORIGEM, num pacote so pros dois casos.
		//
		// Antes o vulto do dash saia do bit `HitEvent.Zanzo`, que NAO carrega posicao -- e o cliente
		// que assistia caia em `corpo.GlobalPosition`, ou seja, desenhava a miragem onde o corpo JA
		// tinha chegado. Quem executava via no lugar certo (ele guarda `_deOndeSai`) e quem assistia
		// via no lugar errado: era esse o "after image dessincronizado".
		//
		// O `S2C.Zanzo` do teleporte ja resolve isso -- ele leva o ponto de PARTIDA. Usar o mesmo
		// canal aqui deixa UM caminho pra miragem em vez de dois que precisam concordar.
		//
		// ============================ E AGORA O ANUNCIO E DA INVESTIDA, NAO DA SKILL ============================
		// O portao era `if (zanzo)` -- ou seja, quem nao sabia a Afterimage arrancava e a zona INTEIRA
		// nao ficava sabendo de nada. Isso estava certo enquanto o unico desenho deste pacote era a
		// miragem (que e da skill); parou de estar quando o BORRAO do deslocamento passou a sair daqui.
		//
		// Borrao nao e tecnica: e o corpo ter passado por ali. Quem responde "houve deslocamento?" e o
		// `Aproximar`, e a resposta dele e o `investiu` -- entao e ele que abre o portao, e a skill vira
		// so o parametro que decide se a MIRAGEM nasce por cima. Um funil, duas camadas.
		//
		// **E POR ISSO QUE NAO HA `if` DE NPC EM LUGAR NENHUM DESTE CONSERTO**: NPC, jogador e corpo
		// possuido (a fera do Oozaru, a furia lendaria) chegam aqui pela mesma linha 366, e saem daqui
		// com o mesmo pacote. Ver `AnunciarZanzo` pro custo em bytes.
		// ======================================================================================================
		// ============================ O INTERRUPTOR DO DEFEITO INJETADO ============================
		// FALSO EM JOGO, SEMPRE -- so a bancada `--borraoteste` o liga, e o que ele reproduz e
		// EXATAMENTE o portao antigo: `if (zanzo)`, ou seja, so quem sabia a Afterimage anunciava. Era
		// esse `if` o defeito inteiro do relato 1 do dono, e um `if` que ninguem consegue por de volta
		// numa bancada e um `if` que a bancada nao sabe estar consertado.
		//
		// Ele mora AQUI e nao dentro do arquivo de teste pela mesma razao escrita no `_dcGradeCega`
		// (`GameServer.Corpos.cs`): o `Mutacao` exige que o criterio seja o MESMO objeto com e sem o
		// defeito. Uma copia da regra escrita na bancada mediria a copia concordando consigo mesma --
		// e este projeto ja catalogou esse cego ("a bancada mede INTENCAO"). Custa uma comparacao de
		// bool por golpe que investiu.
		// ==========================================================================================
		if (_borraoSoComSkill ? zanzo : investiu) AnunciarZanzo(a, a.SaiuDe, vulto: zanzo);

		double tipo = Protocol.PesoDoGolpe(golpe);
		double espera = CombatMath.Cadencia(a.Ficha, tipo);
		ca.Recarga = espera;
		a.AtaqueAte = NowMs() + (long)(espera * 1000);

		// (2026-10-13) O SOCO GASTA UM POUCO DE KI -- *"nao muita coisa, mas pra pelomenos uma luta longa forçar o
		// jogador ter q carregar o ki e gastar vigor"*. Acerte ou erre: e o golpe que custa. Ver `CobrarOKiDoSoco`.
		CobrarOKiDoSoco(a, tipo);

		// bater com a guarda erguida nao existe: o braco que soca e o que estava aparando
		ca.Guardar(false);

		ServerPlayer? alvo = AlvoNaFrente(a);

		// ZANZO CLASH: os dois se acertaram no mesmo instante? Entao este soco nao acontece -- ele
		// VIRA o embate. Conferido depois de achar o alvo (precisa saber em quem eu ia bater) e
		// antes de resolver (senao o dano sairia alem do embate).
		if (alvo != null && TentarEmbate(a, alvo)) return;

		if (alvo == null)
		{
			// SOCAR O AR NAO TREINA (dono, 2026-10-14: *"socar o ar ta dando bp"*). No BYOND treinava, e era o que fazia
			// o novato progredir sozinho num canto do mapa; aqui o poder sai de bater em alguem ou em algo -- o objeto
			// rende pouco (`GanhoDeObjeto`, abaixo) e o ar nada. Ver `GameServer.Ganhos.cs`.
			ca.ZerarCombo();
			if (_diagGolpe) ExplicarSocoNoAr(a, investiu);

			// E SE O "AR" FOR ALGUEM TRANSFORMANDO, QUEM SOCOU FICA SABENDO. Ver
			// `AvisarQueOAlvoEstaEmCena`: sem isto o escudo da cinematica se parece com deteccao de
			// acerto quebrada, e o jogador reporta como bug em vez de entender a regra.
			AvisarQueOAlvoEstaEmCena(a);

			// MAS NEM SEMPRE E AR. Antes daqui o golpe sem alvo simplesmente acabava, e socar uma
			// parede de proposito nao fazia nada -- so o corpo ARREMESSADO derrubava cenario. No
			// original quem soca cenario o quebra (`attack_proc.dm:95-112`), e e assim que se abre
			// caminho numa casa ou se derruba uma arvore sem depender de levar um golpe antes.
			//
			// O NIVEL VAI JUNTO porque ele e o que escolhe o baque: um soco leve na parede soa
			// pequeno e um pesado soa grande, igual a bater num corpo. Sem combo -- nao ha combo
			// contra cenario.
			// (2026-10-27) O SACO DE PANCADA DO DU (o pedido 111): o soco no saco da frente rende o ganho de luta -- ver `GameServer.SacoDoDu.cs`
			if (SocarOSaco(a)) { AnunciarGolpeDesenhado481(a); return; }

			if (SocarCenario(a, (int)Math.Min(3, tipo)))
			{
				a.Ficha.AttackGain(_rng, GainKnobs.GanhoDeObjeto);
				return;
			}

			if (GainKnobs.SocoNoArRendeDeTeste) a.Ficha.AttackGain(_rng);
			AnunciarSocoNoAr(a, zanzo, investiu);
			return;
		}

		// ============================ O UNICO SENTIDO QUE A IA TEM DO OPONENTE ============================
		// Chamado ANTES de resolver, e com o golpe que vai ACONTECER -- acertando, sendo aparado ou
		// errando, tanto faz: o que um lutador ve e o GESTO, e nao o resultado. A partir daqui o
		// cerebro estima a cadencia e prepara a guarda pro proximo (`Cerebro.ViuUmGolpe`).
		//
		// **E POR ISSO QUE ELE NAO LE O `alvo.Combate.Recarga`.** O servidor tem na mao o instante
		// exato do proximo soco de qualquer um -- daria uma IA que apara SEMPRE, impossivel de
		// enganar e sem nada pra o jogador descobrir. Aqui ela aprende apanhando, com atraso
		// (`TempoDeReacao`) e com erro, e o jeito de vencê-la e quebrar o proprio ritmo.
		//
		// Vale pro clone da mente, pro NPC e pro corpo possuido -- e nao vale pra jogador nenhum,
		// porque `Cerebro` nulo e a definicao de "quem dirige e o dono".
		alvo.Cerebro?.ViuUmGolpe();

		CombatState cd = alvo.Combate;
		double angulo = MeleeArea.AnguloDeChegada(alvo.Pos, alvo.Facing, a.Pos);

		// O NIVEL DO BAQUE sai daqui, ANTES de resolver: `min(3, tipo + min(1, combo))` do
		// original. Um soco leve isolado soa pequeno; o mesmo soco no meio de uma sequencia
		// soa medio; o pesado soa grande. E o que faz a briga esquentar no ouvido.
		int nivel = (int)Math.Min(3, tipo + Math.Min(1, ca.Combo));

		// O ESTILO ENTRA COMO DANO PLANO, nao como multiplicador -- e o `dmg += compareStyles(M)`
		// do original. Teto de 10: estilo desempata luta parelha, nao vence luta perdida.
		// (QUEM APANHA DE BICHO NAO ENTRA EM "LUTA DE VERDADE": o relogio dele e guardado aqui e devolvido logo
		// abaixo -- ver `GolpeDeBichoNaoTreina`. A tag de combate, que e o que o jogador ve e ouve, fica.)
		double lutaDoAlvo = cd.LutandoDeVerdade;
		GolpeResultado r = MeleeResolver.Resolver(ca, cd, angulo, _rng, tipo, DanoDeEstilo(a, alvo));
		if (GolpeDeBichoNaoTreina(a)) cd.LutandoDeVerdade = lutaDoAlvo;
		MarcarAgressao(alvo, a);
		AoGolpeRacial(a, alvo, r);   // (v0.4.0) as passivas dos dois lados -- `GameServer.Passivas.cs`
		SocoDojo412(a, alvo, r);
		if (_diagGolpe) ExplicarGolpe(a, alvo, r, angulo, investiu);

		// ============================ OS GANCHOS DAS DISCIPLINAS DIVINAS ============================
		// O `ChanceEsquiva` que o resolvedor consultou foi escrito pelo Ultra Instinto, entao uma
		// esquiva com a passiva ligada E uma esquiva do instinto -- e ela paga maestria e empilha o
		// bonus. Sem esta linha a Autonomous Evasion funcionaria e nunca ensinaria nada.
		//
		// LE `EsquivaAtiva`, E NAO O DESFECHO. Desde que a pontaria que falha voltou a ser
		// `Desfecho.Esquivou` (que e o `hit = 0` do `CombatMovement.dm:192`, e sempre foi), o desfecho
		// sozinho diria "instinto" toda vez que alguem rapido saisse da frente -- e o Ultra Instinto
		// ganharia maestria de graca, sem estar ligado. O DM ja separa os dois: a esquiva por
		// velocidade e `:192` e a do instinto e o `ui_try_evade` de `:212`.
		if (r.EsquivaAtiva) AoEsquivarPorInstinto(alvo);

		// E a AURA OF DESTRUCTION filtra o que passou: reduz o dano, devolve recuo em quem bateu e
		// guarda o golpe pra Destruction Explosion. Fica DEPOIS do resolvedor porque o corpo ja foi
		// ferido la dentro -- ver `AuraFiltraDano`, que desconta a diferenca.
		if (r.Dano > 0) AplicarAuraDepoisDoGolpe(alvo, a, r.Dano, ehKi: false);
		// ==========================================================================================

		// A DIRECAO DO SOCO FICA GUARDADA NO ALVO. E ela que deita o corpo se este golpe derrubar --
		// no ar e no chao, o mesmo angulo. Ver `ServerPlayer.DirecaoDeitado`.
		//
		// O VETOR E O MESMO DO ARREMESSO (`MeleeArea.Frente` do atacante), e nao a diferenca entre
		// as duas posicoes: os corpos ficam colados quando o soco acerta, e um vetor de dois pixels
		// e ruido -- a direcao do golpe e pra onde quem bateu estava virado.
		//
		// PELA PORTA DO CORPO, e nao escrevendo no campo: e la que mora a regra de quem NAO gira (o
		// morto, que e a foto de como caiu) -- ver `ServerPlayer.ApontarRumoDoGolpe`.
		if (r.Encostou) alvo.ApontarRumoDoGolpe(MeleeArea.Frente(a.Facing));

		if (r.Encostou) ca.SomarCombo();
		else ca.ZerarCombo();          // errou, foi aparado de longe ou tomou contra: recomeca

		// LUTAR ENSINA OS DOIS. Quem bate ganha pela troca, quem apanha ganha pelo gap de
		// poder -- encarar alguem mais forte e o ganho mais rapido do jogo.
		//
		// ============================ E TREINAR CONTRA O PROPRIO MESTRE PAGA MAIS ============================
		// O segundo parametro do `FightGainMult` existe desde que a funcao foi portada e **nunca
		// tinha sido passado**: sete chamadores, todos com um argumento so -- a API orfa do padrao
		// "sigilo do BP", uma regra escrita e desligada. O `EhMeuMestre` (`GameServer.Mestre.cs`) e
		// o `mst_is_my_master` do DM, lido a cada golpe como la (`combatgains.dm:88-100`).
		//
		// A PERGUNTA E FEITA NOS DOIS SENTIDOS E ELA NAO E SIMETRICA: quem tem mestre ganha ate 3x
		// batendo nele; o mestre batendo no aluno cai no teto geral (2x, e na pratica 1x, porque ele
		// e o mais forte). E o desenho do DM -- o bonus e de quem esta aprendendo.
		// ==============================================================================================
		// E ENTRE DOIS JOGADORES, SO NUMA TROCA (dono, 2026-10-14): `FatorDaLuta` da 2x se o outro te atacou nos
		// ultimos 10 s e nada se nao -- pros dois lados do golpe. Contra NPC, 1. E por cima, a barra de quem ganha (o pedido 162) e o inimigo
		// dele (2026-12-07, o pedido 308: o muito mais fraco rende menos, o letal o dobro). Ver `GameServer.Ganhos.cs`.
		double luta = FatorDaLuta(a, alvo);
		if (luta > 0) a.Ficha.AttackGain(_rng, luta * a.Ficha.FightGainMult(alvo.Ficha, EhMeuMestre(a, alvo), EhColegaDeMestre(a, alvo)));
		// (MENOS QUEM APANHA DE BICHO: um lobo que nao cansa nao e parceiro de treino -- ver `GolpeDeBichoNaoTreina`.)
		// (2026-10-28, o pedido 148) quem apanha ganha pela PROPRIA barra de poder (`quemGanha`), e nao pela de quem bateu.
		if (luta > 0 && r.Encostou && !GolpeDeBichoNaoTreina(a))
			alvo.Ficha.AttackGain(_rng, FatorDaLuta(a, alvo, quemGanha: alvo) *
				alvo.Ficha.FightGainMult(a.Ficha, EhMeuMestre(alvo, a), EhColegaDeMestre(alvo, a)), recebido: true);

		// O contra-ataque devolve o golpe: quem bloqueou na hora certa acerta de volta.
		if (r.Desfecho == Desfecho.Contra)
		{
			GolpeResultado devolta = MeleeResolver.Resolver(
				cd, ca, MeleeArea.AnguloDeChegada(a.Pos, a.Facing, alvo.Pos), _rng, tipo);
			MarcarAgressao(a, alvo);
			ResolverDesfecho(alvo, a, devolta);
			AnunciarGolpe(alvo, a, devolta, 2, zanzo: false);   // o contra nao investe
		}

		// QUEM EU SOQUEI E QUANDO -- e o que deixa o proximo golpe DELE ser reconhecido como troca
		// simultanea. Ver `TentarEmbate`.
		a.UltimoAlvo = alvo.Id;
		a.UltimoSocoMs = NowMs();

		ResolverDesfecho(a, alvo, r);
		AnunciarGolpe(a, alvo, r, nivel, zanzo, investiu);

		// APANHOU COM UM RAIO NA MAO (dono, 2026-09-07): fora de disputa o raio DELE cai; dentro dela o
		// golpe pesa no medidor. Ver `GameServer.Feixe.cs`.
		if (r.Encostou) AoLevarGolpeComRaioNaMao(alvo, a);

		// O CORPO SAI DO LUGAR. Vem DEPOIS do dano, como no original (`attack cmn.dm:110`, logo
		// apos o `hitProc`): o arremesso e consequencia do golpe que ACERTOU, e o `Impact` le o
		// dano ja calculado. Golpe aparado ou esquivado nao arremessa -- `r.Encostou` diz isso.
		if (r.Encostou) TentarEmpurrar(a, alvo, r.Dano, golpe);

		// O CHAO RACHA sob um golpe pesado ou critico. Ver `RacharChao`.
		if (r.Encostou && (golpe == Protocol.Golpe.Pesado || r.Desfecho == Desfecho.Critico))
			RacharChao(a.Zone, alvo.Pos, Math.Max(a.Ficha.expressedBP, alvo.Ficha.expressedBP));
	}

	/// <summary>
	/// DEFEITO INJETADO (`--raivateste`, familia 14): o golpe que acabou de matar volta a ser tratado como golpe em cadaver -- a
	/// morte por soco, tiro de ki ou tecnica sem consequencia nenhuma (o port de 2026-09-05 a 2026-10-23). Lido pelo
	/// <see cref="ResolverDesfecho"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool MorteDoGolpeEngolidaDeTeste;

	/// <summary>As consequencias fora do corpo: nocaute, morte, Zenkai.</summary>
	private void ResolverDesfecho(ServerPlayer a, ServerPlayer d, GolpeResultado r)
	{
		// O RITMO DE TREINO JA MUDOU: quem ajusta o `tailgain` e o `SoltarPecas`, no instante em que o
		// rabo cai por QUALQUER funil (ver `GameServer.Pecas.cs`). Aqui so se conta a historia.
		if (r.RaboArrancado)
			GD.Print($"[server] {a.Name} ARRANCOU O RABO de {d.Name}"
					 + $" (ritmo de treino de {d.Name}: x{d.Ficha.tailgain})");

		// O CONVIVIO POR GOLPE (dono, 2026-09-05): trocar golpes tambem e conhecer -- ver
		// `ConvivioPorGolpe`. Fica aqui, e nao no `Atacar`, porque este e o ponto que ja
		// responde "este golpe teve consequencia".
		// UM CADAVER NAO TEM VIDA SOCIAL NEM CAI: quem ja esta morto nao "e nocauteado", nao rende convivio e
		// nao entra no luto de ninguem. O golpe feriu o corpo (ver `MeleeResolver`), e e so isso que ele faz.
		// (2026-10-23) MENOS O CADAVER QUE ESTE GOLPE ACABOU DE FAZER -- o dono: *"quando matei ele n ficou furioso"* (o nocaute
		// enfurecia). O `Morrer()` roda DENTRO do golpe (`MeleeResolver.AplicarNoMembro`), entao quem ele matou ja chega aqui
		// morto, e este corte engolia a morte inteira desde 2026-09-05: o `AoPerderALuta(morreu: true)` la de baixo -- o luto de
		// quem viu, a saga do Majin, o karma, a sucessao -- nunca rodava pra morte por soco, tiro de ki ou tecnica. E `r.Morreu`
		// so e verdade quando ESTE golpe matou: o `Morrer()` de quem ja estava morto devolve falso.
		if (EhCadaver(d) && (!r.Morreu || MorteDoGolpeEngolidaDeTeste)) return;
		if ((r.Dano > 0 || r.Decepou || r.RaboArrancado) && d.Combate != null)
			TalvezIrritar(d, a, r.Decepou || r.RaboArrancado);
		// O GOD'S TEMPER conta o dano que ENCOSTOU no Deus da Destruicao (soco e tiro saem daqui) -- ver
		// `ContarGolpeNoTemper`, em `GameServer.KitDoDeus.cs`.
		if (r.Encostou) ContarGolpeNoTemper(d);
		if (r.Encostou) ConvivioPorGolpe(d, a);
		// E TROCAR GOLPES COM QUEM TEM KI DIVINO ACORDA O SEU (dono, 2026-10-10) -- ver `GameServer.GodKi.cs`.
		if (r.Encostou) ExposicaoPorGolpe(a, d, r);

		// (2026-10-15) O MAJIN QUE SE DESFEZ perdeu a luta como quem caiu -- o mesmo funil da derrota (o Zenkai, o luto de
		// quem gostava dele). Quem conta pro jogador e o gancho `AoSeDesfazer` (`GameServer.MajinDesfeito.cs`).
		if (r.Desfez)
		{
			GD.Print($"[server] {a.Name} DESFEZ {d.Name} em pedacos ({r.Membro})");
			AoPerderALuta(d, a, morreu: false);
		}

		if (r.Nocauteou)
		{
			GD.Print($"[server] {a.Name} NOCAUTEOU {d.Name} ({r.Membro})");
			// DERROTADO E NOCAUTEADO **OU** MORTO. Sem esta linha o Zenkai nunca aconteceria em
			// luta amistosa (golpe nao-letal e o padrao, e ali ninguem morre) -- justamente onde
			// a mecanica mais faz sentido. A recarga de uma hora impede o dobro quando o nocaute
			// vira morte na sequencia.
			//
			// E DESDE QUE A AMIZADE EXISTE ISTO FAZ MAIS UMA COISA: quem gostava de quem caiu, e
			// estava vendo, entra em RAIVA COMUM -- a que abre as formas de raiva pelo preco com agio. Ver
			// `AoPerderALuta`, que e o funil unico das consequencias de derrota.
			AoPerderALuta(d, a, morreu: false);
		}

		if (!r.Morreu) return;

		// O PRAZO NAO E ESCRITO AQUI: `CombatState.Morrer()` ja avisou o `AMorteAconteceu`, que e o
		// unico lugar que arma o relogio da morte. Ver `GameServer.Alem.cs`.
		GD.Print($"[server] {a.Name} MATOU {d.Name} ({r.Membro})");

		// ZENKAI: perder pra alguem mais forte arranca poder do corpo. E pago na hora, direto
		// no BP base -- e recompensa, nao treino, entao nao passa pelo CapCheck. A concessao e
		// a MESMA do nocaute (ver GameServer.Raciais.cs), inclusive a recarga.
		// E o LUTO, aqui com o grau EXTREMO -- e ele que abre o SSJ1.
		AoPerderALuta(d, a, morreu: true);
	}

	// =====================================================================
	// O ARRANQUE (o "dash")
	// =====================================================================
	/// <summary>
	/// FECHAR A DISTANCIA ANTES DE SOCAR. E o `Attack()` do original: aperta ataque, o
	/// personagem VAI ate quem esta na frente e so entao bate.
	///
	/// Dois alcances, e a diferenca e a tecla:
	///   * SHIFT + ESPACO (<paramref name="longo"/>) -- investida de cinco tiles, e o golpe
	///     que sai dela ja e o pesado;
	///   * so ESPACO -- passo curto de dois tiles e meio, so pra nao errar um soco por meio
	///     metro de distancia. Custa metade do Ki.
	///
	/// MORA INTEIRO NO SERVIDOR, e isso e deliberado: um arranque e um salto de posicao, e
	/// salto de posicao calculado no cliente e exatamente o que a validacao de movimento
	/// existe pra recusar. Feito aqui, o cliente so aperta a tecla -- a posicao nova volta
	/// como correcao e o golpe volta como relato, os dois ja decididos.
	/// </summary>
	/// <returns>
	/// Houve deslocamento de verdade. E o que decide a IMAGEM REMANESCENTE: o dono viu que
	/// "shift + espaco mesmo sem ninguem perto" deixava miragem parado no lugar, e miragem de quem
	/// nao saiu do lugar e o oposto do que o Zanzoken quer dizer. Todos os `return` daqui sao
	/// "nao investiu": corpo que nao pode sair do lugar (o `PodeMexerOCorpo` e a paralisia -- ver a
	/// recusa no topo), sem alvo, ja colado, sem Ki, em recarga, ou parede no caminho.
	/// </returns>
	private bool Aproximar(ServerPlayer a, bool longo)
	{
		long agora = NowMs();
		if (a.Combate == null || agora < a.DashLivreEm) return false;

		// ============================ PLANTADO NAO ARRANCA -- `speedy.dm:225` ============================
		// O arranque e um DESLOCAMENTO (`a.Pos = destino`, abaixo), e deslocamento neste port tem UM
		// portao: o `PodeMexerOCorpo`. Este metodo nao perguntava a ele -- e o corpo que o funil de vetor
		// diz que nao sai do lugar saia quinze tiles de uma vez.
		//
		// O DM tem a recusa com todas as letras: a corrida do `Attack()` (`RushAttack`,
		// `attack_bck.dm:93-94`) confere `canmove` a cada passo e desiste -- *"Your rush fails since you
		// can't move!"* (`speedy.dm:225-228`) --, e `canmove = 0` e justamente quem carrega ou segura um
		// raio (`beams.dm:291`).
		//
		// QUEM ACHOU FOI A IA (`--kideponta`, "colado ele NAO atira dali", vermelho desde a investida da
		// IA em `a55b464`): o NPC recua ate a janela, solta o `Ki_Wave` (0,67 s de carga com o corpo
		// enraizado), a pausa do tiro faz o cerebro trocar `Atirar` por `Pressionar`, a investida pesada
		// sai -- e o corpo PLANTADO salta ate a `DistanciaDeParada`. O raio nascia com o alvo a
		// exatamente 32 px: a queima-roupa que a janela do `TecnicasDeLonge` existe pra impedir. O
		// jogador tinha o mesmo atalho por ESTA porta (SHIFT+ESPACO com o raio carregando), porque o
		// `C2S.Action` cai neste mesmo metodo. (O teleporte do duplo clique, `C2S.Zanzoken`, e OUTRA
		// porta e nao passa por aqui -- o DM o recusa com o raio na mao, `!usr.beaming` em `click.dm:54`,
		// e o port recusa LA, no topo do `Zanzoken`, pelo CANAL inteiro -- e nao pelo funil todo daqui,
		// porque aquele `DblClick` nao le `canmove`: la entram so as letras que a linha do DM escreve, cada uma
		// pelo estado que o port guarda no lugar do bit. O porque (e a divergencia da fase de carga) esta
		// no `GameServer.Zanzoken.cs`, e a `--kideponta` mede as duas portas lado a lado, familia 7.)
		//
		// O SOCO CONTINUA -- so o DESLOCAMENTO e recusado: o arranque E o passo curto do "perto demais"
		// la embaixo, que tambem escreve `a.Pos`. As entradas do funil foram escritas como "continua
		// socando, so nao sai do lugar" (raio na mao, paralisia, esmagamento), e as duas coisas sao sair
		// do lugar. A recusa e calada e de graca, como as outras deste metodo (sem alvo, sem Ki, parede).
		//
		// A PARALISIA E PERGUNTADA ANTES, E SEM SORTEIO. No funil ela e a fresta do DM -- uma em doze
		// tentativas de PASSO escapa (`movement handler.dm:89`, ver `Paralisado`) --, e ela faz sentido pro
		// passo: quem esta paralisado se arrasta, um tile por vez. Aplicada ao arranque, a mesma fresta
		// deixaria um em cada doze golpes saltar ate quinze tiles: quem martela SHIFT+ESPACO paralisado
		// foge em poucos segundos, que e o contrario do que a tecnica existe pra fazer. Perguntada antes,
		// ela tambem nao gasta o `_rng` a cada golpe de quem esta paralisado.
		//
		// DIVERGENCIAS DECLARADAS:
		//   * o DM so pergunta `canmove`; aqui vale o funil inteiro (agarrado, paralisado, prensado,
		//     carregando Ki, em cena, arrastado por feixe...), porque cada entrada dele diz "nao anda" e
		//     uma investida e o jeito mais rapido de andar;
		//   * o DM cobra os `15*BaseDrain` antes da corrida (`attack_bck.dm:83`) e avisa quando ela falha;
		//     aqui a recusa e de graca e calada -- um aviso sairia em TODO soco de quem esta preso,
		//     inclusive os de perto, que no DM nem passam pela corrida;
		//   * o teleporte de Zanzoken do DM (`attack_bck.dm:84-90`, `src.Move(nT)`) nao confere `canmove`;
		//     aqui ele E este arranque e fica recusado junto -- o `Rumo` do raio e cravado no `Disparar`
		//     (ver o `turnlock` no `Atacar`), e um corpo que salta com o raio na mao deixaria a mao num
		//     lugar e a boca do feixe noutro;
		//   * o PASSO CURTO do DM (`step(src,get_dir(src,target),32*move_boost)`, `attack_bck.dm:108-116`)
		//     tambem nao confere `canmove` -- o `canmove` do DM so zera o laco de andar (`movement
		//     handler.dm:130`) e a corrida. Aqui ele e recusado pelo mesmo motivo do Zanzoken: a cauda do
		//     raio segue o corpo e a cabeca nao, e um passo com o raio na mao entortaria o feixe;
		//   * a paralisia do DM so mora no laco de andar (`movement handler.dm:89`), e la um paralisado
		//     ainda corria (`RushAttack` so pergunta `canmove`). Aqui ela recusa o deslocamento do golpe
		//     SEMPRE -- ver acima por que sem a fresta de um em doze.
		// ================================================================================================
		if (ParalisiaAtiva(a.Id) || !PodeMexerOCorpo(a)) return false;

		// BICHO NAO INVESTE (dono, 2026-10-10: *"eles n teleportam nem nada, sao animais comuns"*). O arranque
		// e um SALTO de posicao -- ate quinze tiles com o alvo marcado, e a IA marca quem enfrenta --, e num
		// lobo isso e exatamente o teleporte que o pedido proibe. Recusado inteiro, o passo curto junto: ele
		// chega andando (o cerebro dele ja encosta ate dentro do alcance do soco, `Animais.DistanciaDoBote`).
		if (EhAnimal(a) && !Jandirus.Core.Npc.Animais.InvesteDeTeste) return false;

		float alcance = longo ? AlcanceDoDash : AlcanceDoPasso;
		// O MARCADO ESTICA O ARRANQUE LONGO ATE OS 15 TILES DO DM. Ver `AlcanceDoDashMarcado`.
		ServerPlayer? alvo = AlvoParaArranque(a, alcance, longo ? AlcanceDoDashMarcado : alcance);
		if (alvo == null) return false;

		double custo = a.Ficha.MaxKi * CustoDashKi * (longo ? 1 : 0.5) * a.Ficha.FatorDeKiDoEstado;   // (2026-11-01, o pedido 220) o morto paga 25% menos
		if (a.Ficha.Ki < custo) return false;

		// PARA ONDE: a um TILE do alvo, na linha que liga os dois. Encostado, nao POR CIMA --
		// parar dentro do alcance do soco mas colado empilha um sprite no outro, que foi
		// exatamente o que apareceu na primeira versao.
		Vec2 d = alvo.Pos - a.Pos;
		float dist = d.Length;

		// ============================ INVESTIDA PRECISA SER UMA INVESTIDA ============================
		// A conta antiga so exigia `dist > DistanciaDeParada` -- ou seja, a 40 px do alvo ela
		// disparava e deslocava OITO pixels. O jogador via o rasgo, ouvia o som e ganhava a miragem
		// por um passo que nao existiu; e o que o dono descreveu como "o personagem ta dando tp mesmo
		// estando pertinho do outro".
		//
		// Agora o que importa e o DESLOCAMENTO, e ele tem que valer pelo menos um tile. Vale igual
		// pros dois golpes -- o que muda entre leve e pesado e o ALCANCE (ate onde a investida busca
		// alguem), nao o quao curta ela pode ser.
		// =============================================================================================
		if (dist - DistanciaDeParada < DeslocamentoMinimo)
		{
			// PERTO DEMAIS PRO ARRANQUE, LONGE DEMAIS PRO SOCO -- o pior lugar do combate.
			//
			// O dono: "as vezes vc n da tp pq ta perto mas n o suficiente pra bater ai vc soca o nada
			// e e anti climatico". Ele esta certo, e a culpa era do piso que eu mesmo pus: sem
			// investida o corpo ficava parado a 40 px e o soco (que alcanca 40) passava raspando.
			//
			// Entao o corpo ANDA o resto. Nao e investida -- nao ha rasgo, som nem miragem, e a
			// funcao devolve `false` --, e so o passo que faltava pra o punho chegar. A parede
			// continua mandando: o mesmo teste de caminho de sempre.
			// O `modo` VAI JUNTO: quem esta nadando fecha esse meio metro por cima da agua, como faz
			// andando. Sem ele a agua viraria uma parede que so aparece na hora de socar -- a
			// excecao esquecida que a `ClasseDeAgua` existe pra evitar.
			if (dist > CombatKnobs.Alcance && mapaDoAtaque(a) is { } m
				&& !MoveRules.PathOccupied(m, a.Pos, a.Pos + d.Normalized() * (dist - DistanciaDeParada),
										   ModoDeTravessiaDe(a)))
			{
				a.Pos += d.Normalized() * (dist - DistanciaDeParada);
				a.Facing = MoveRules.FacingFrom(d, a.Facing);
				a.LastInputMs = agora;
				a.CorrecaoEsperadaAte = agora + 500;
				a.SeqDoTeleporte = a.SeqInput;
				a.OrcamentoPx = 0;

				var passo = Protocol.Begin(Protocol.S2C.Correction);
				passo.Put(a.SeqInput);
				passo.PutVec(a.Pos);
				a.Peer?.Send(passo, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
			}
			return false;
		}

		Vec2 destino = a.Pos + d.Normalized() * (dist - DistanciaDeParada);

		// PAREDE MANDA MAIS QUE O ARRANQUE. Sem esta checagem, investir contra um muro com
		// alguem do outro lado atravessaria a parede -- o unico jeito de andar por dentro dela.
		ZoneCollision? mapa = MapaDoSalto(a.Zone);   // planeta gerado tambem tem parede: ver `MapaDoSalto`
		if (mapa != null && MoveRules.PathOccupied(mapa, a.Pos, destino, ModoDeTravessiaDe(a))) return false;

		a.Ficha.Ki -= custo;
		a.SaiuDe = a.Pos;   // pra miragem: e daqui que o vulto nasce, e nao de onde ele chegou
		a.Pos = destino;
		a.Facing = MoveRules.FacingFrom(d, a.Facing);   // chega OLHANDO pro alvo
		a.DashLivreEm = agora + RecargaDashMs;
		a.LastInputMs = agora;   // o cliente vai reportar da posicao NOVA: nao conta como passo
		// os pacotes que o cliente ja mandou com a posicao ANTIGA vao chegar e ser corrigidos.
		// Isso e o arranque funcionando, nao um cliente desonesto -- nao conta no medidor.
		a.CorrecaoEsperadaAte = agora + 500;   // + a SEQUENCIA: input montado antes deste instante nao opina sobre onde o corpo esta
		a.SeqDoTeleporte = a.SeqInput;

		// a posicao nova precisa chegar ao dono AGORA, senao o proximo pacote dele parte do
		// lugar antigo e o servidor devolve correcao em cima de correcao
		var w = Protocol.Begin(Protocol.S2C.Correction);
		w.Put(a.SeqInput);   // O PACOTE TEM DUAS PARTES desde o conserto do dash:
		// sequencia + posicao. Escrever so a posicao aqui mandava um pacote MALFORMADO --
		// o cliente leria a coordenada X como se fosse a sequencia.
		w.PutVec(a.Pos);
		a.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		return true;   // investiu de verdade: houve deslocamento
	}

	/// <summary>
	/// Quem esta na frente e vale um arranque. O cone e o mesmo do soco; o que muda e o
	/// comprimento -- e por isso que o arranque pega quem esta "mais ou menos" na frente e
	/// ignora quem esta ao lado.
	/// </summary>
	/// <summary>O mapa da zona de quem ataca. Atalho -- o `Aproximar` consulta duas vezes.</summary>
	private ZoneCollision? mapaDoAtaque(ServerPlayer a) => MapaDoSalto(a.Zone);

	/// <param name="alcanceMarcado">
	/// O alcance de quem foi MARCADO, que e maior (ver <see cref="AlcanceDoDashMarcado"/>). Separado do
	/// <paramref name="alcance"/> porque as duas buscas respondem perguntas diferentes: o cone ADIVINHA
	/// em quem voce quis bater (e por isso e curto), e a marca voce DECLAROU.
	/// </param>
	private ServerPlayer? AlvoParaArranque(ServerPlayer a, float alcance, float alcanceMarcado)
	{
		// MARCADO PRIMEIRO. So precisa estar no ALCANCE -- o cone nao entra: quem marcou ja
		// disse em quem quer bater, e obrigar a mirar de novo com o mouse seria pedir a mesma
		// informacao duas vezes.
		if (Marcado(a) is { } mira)
		{
			float d2 = (mira.Pos - a.Pos).LengthSquared;
			if (d2 <= alcanceMarcado * alcanceMarcado && d2 > DistanciaDeParada * DistanciaDeParada) return mira;
			return null;   // marcou alguem longe demais: nao arranca atras de outro sem querer
		}

		ServerPlayer? melhor = null, melhorCadaver = null;
		float melhorDist = float.MaxValue, melhorDistCadaver = float.MaxValue;
		Vec2 frente = MeleeArea.Frente(a.Facing);

		foreach (ServerPlayer o in ZoneList(a.Zone.Hash))
		{
			if (o == a || o.Combate.Intocavel) continue;
			if (BarrarNaLiga412(o, a.Combate)) continue;
			if (PouparNoCerco(a, o)) continue;   // (2026-12-15, o pedido 391) nem o destino do arranque
			if (!AlcancaPelaAltura(a, o)) continue;

			Vec2 d = o.Pos - a.Pos;
			float dist2 = d.LengthSquared;
			if (dist2 > alcance * alcance) continue;
			// ja esta de frente: nao ha o que fechar, o soco normal resolve
			if (dist2 <= DistanciaDeParada * DistanciaDeParada) continue;
			if (MeleeArea.Angulo(frente, d) > CombatKnobs.MeioAnguloCone) continue;

			// O CADAVER TAMBEM E CORPO (ver `AlvoNaFrente`): entra na busca, mas so leva o arranque quando
			// nao ha ninguem VIVO no cone.
			if (EhCadaver(o))
			{
				if (dist2 < melhorDistCadaver) { melhorDistCadaver = dist2; melhorCadaver = o; }
				continue;
			}
			if (dist2 >= melhorDist) continue;
			melhorDist = dist2;
			melhor = o;
		}
		return melhor ?? melhorCadaver;
	}

	/// <summary>
	/// Quem esta no cone do golpe. O MAIS PROXIMO leva -- socar nao acerta dois de uma vez.
	///
	/// **SO PRA GOLPE.** Ele pula quem esta `Intocavel`, e essa e uma regra de quem APANHA. Verbo que nao
	/// bate (ensinar, convidar) pergunta ao <see cref="QuemEstaNaFrente"/>.
	///
	/// ============================ O CADAVER E CORPO, E APANHA (dono, 2026-09-05) ============================
	/// *"corpos mortos ainda sao corpos de personagem, entao deveria dar pra atacar e ferir mais (e
	/// claramente eles nao regeneram pq ja estao mortos)"*. Ate aqui o morto era ignorado ("o corpo esta no
	/// chao, nao no caminho"). Agora ele entra na busca -- mas quem esta VIVO no cone tem preferencia, senao
	/// um corpo caido entre dois lutadores viraria escudo e o soco que era pro inimigo iria pro chao. O corpo
	/// so leva quando nao ha mais ninguem de pe na frente. Quem NAO o alveja e a IA (`PresaDoNpc` e
	/// `PresaDoHostil` pulam `dead`): NPC nao surra defunto.
	/// ============================================================================================================
	/// </summary>
	private ServerPlayer? AlvoNaFrente(ServerPlayer a)
	{
		// MARCADO PRIMEIRO, e so a DISTANCIA conta. O `Atacar` ja virou o personagem pra ele,
		// entao normalmente o cone tambem aprovaria -- mas com dois colados o cone aprova os
		// dois, e e ai que marcar tem que decidir.
		if (Marcado(a) is { } mira
			&& (mira.Pos - a.Pos).LengthSquared <= CombatKnobs.Alcance * CombatKnobs.Alcance)
			return mira;

		ServerPlayer? melhor = null, melhorCadaver = null;
		float melhorDist = float.MaxValue, melhorDistCadaver = float.MaxValue;

		foreach (ServerPlayer o in ZoneList(a.Zone.Hash))
		{
			if (o == a || o.Combate.Intocavel) continue;
			if (BarrarNaLiga412(o, a.Combate)) continue;
			if (PouparNoCerco(a, o)) continue;   // (2026-12-15, o pedido 391) um espectador no cone nao e a presa
			// ============================ QUEM ALCANCA QUEM, POR ANDAR ============================
			// Antes desta linha o alcance era so horizontal, e voar nao mudava NADA no combate --
			// dois corpos a 20 tiles de altura de diferenca socavam um ao outro normalmente, o que
			// tornava a altitude decoracao. As regras (assimetricas!) moram no `Voo.PodeAcertar`.
			// ====================================================================================
			if (!AlcancaPelaAltura(a, o)) continue;
			if (!MeleeArea.NoAlcance(a.Pos, a.Facing, o.Pos)) continue;

			float dist = (o.Pos - a.Pos).LengthSquared;
			if (EhCadaver(o))
			{
				if (dist < melhorDistCadaver) { melhorDistCadaver = dist; melhorCadaver = o; }
				continue;
			}
			if (dist >= melhorDist) continue;
			melhorDist = dist;
			melhor = o;
		}
		return melhor ?? melhorCadaver;   // o vivo primeiro; o corpo so quando nao ha vivo na frente
	}

	/// <summary>
	/// ============================ QUEM ESTA NA FRENTE PRA UM **GESTO**, E NAO PRA UM GOLPE ============================
	/// A segunda resposta pra "quem esta na minha frente", e ela existe porque a primeira
	/// (<see cref="AlvoNaFrente"/>) carrega uma regra de GOLPE: pular `Combate.Intocavel` (cena de
	/// transformacao, carencia de renascimento, espera do torneio). No DM essa regra mora no `doAttack`
	/// (`attack cmn.dm:98`, `M.attackable`): ela barra o SOCO, e nao a lista de quem esta ao lado. Os verbos
	/// que nao batem varrem a vizinhanca SEM perguntar `attackable`:
	///
	///   * `Teach_Skill` -- `for(var/mob/M in view(1))` (`teachable.dm:12-13`);
	///   * `Ensinar_Ultra_Instinct` / `Ensinar_Power_of_Destruction` -- `oview(1)` + `P.client`
	///     (`UltraInstinct.dm:116-117`, `UltraEgo.dm:134-135`);
	///   * `mst_front_targets` -- `client` + `signature` (`MasterStudent.dm:416-420`).
	///
	/// Com o do soco nesses verbos, o aluno no meio da estreia do SSJ ficava INVISIVEL pra quem ensina:
	/// "nao ha ninguem na sua frente", com o corpo parado ali.
	///
	/// O ALCANCE E O DO SOCO, pelas mesmas funcoes (<see cref="AlcancaPelaAltura"/> + `MeleeArea.NoAlcance`):
	/// "consigo encostar nele?" tem uma resposta so neste port. O que cada verbo escolhe e so a LISTA DE QUEM
	/// CONTA (<paramref name="conta"/>), que e a letra do DM de cada um.
	///
	/// O CADAVER NAO CONTA NUNCA: no DM ele e um `obj/mobCorpse`, e os `for(var/mob ...)` nem o veem (o do
	/// soco o aceita a pedido do dono, e so pra apanhar). O MARCADO vem primeiro quando esta na lista -- e o
	/// que o `input()` do DM faz quando a vizinhanca tem mais de um; sem marca, o mais proximo.
	/// =============================================================================================================
	/// </summary>
	private ServerPlayer? QuemEstaNaFrente(ServerPlayer a, Func<ServerPlayer, bool> conta)
	{
		ServerPlayer? melhor = null;
		float melhorDist = float.MaxValue;
		foreach (ServerPlayer o in ZoneList(a.Zone.Hash))
		{
			// (2026-10-18) o corpo escondido de quem o Neo Tuffle possui nao esta "na frente" de ninguem: ele anda dentro do Tuffle
			// (`GameServer.NeoTuffle.cs`), e quem pega um nocauteado -- a captura, os kits, a absorcao -- pegaria um corpo invisivel.
			if (o == a || EhCadaver(o) || o.PossuidoPor != 0 || !conta(o)) continue;
			if (!AlcancaPelaAltura(a, o) || !MeleeArea.NoAlcance(a.Pos, a.Facing, o.Pos)) continue;
			if (o.Id == a.AlvoId) return o;

			float dist = (o.Pos - a.Pos).LengthSquared;
			if (dist >= melhorDist) continue;
			melhorDist = dist;
			melhor = o;
		}
		return melhor;
	}

	/// <summary>
	/// ============================ "NAO ADIANTOU": O RETORNO PRA QUEM SOCOU UM CORPO EM CINEMATICA ============================
	/// O escudo da transformacao entra pelo `CombatState.Intocavel`, e `Intocavel` tira o corpo da
	/// BUSCA -- o <see cref="AlvoNaFrente"/> pula, o <see cref="AlvoParaArranque"/> pula, o
	/// <see cref="Marcado"/> pula. Sem alvo, o golpe cai no ramo do vazio e quem socou recebe o corte
	/// do punho no ar e **mensagem nenhuma**.
	///
	/// Isso e aceitavel nos poucos segundos da carencia de renascimento, e e inaceitavel nos 140 s da
	/// cena do SSJ3: um jogador socando um corpo parado na frente dele e atravessando por dois minutos
	/// nao le "ele esta protegido", le "a deteccao de acerto quebrou" -- e reporta como bug. O escudo
	/// que ninguem entende e metade do trabalho.
	///
	/// **O MAIS DISCRETO QUE O JOGO JA TEM**: uma linha de texto pra quem socou, e so pra ele. O port
	/// nao tem desfecho de "dano zero" pra reusar -- `Esquivou` e `Aparou` sao gestos do DEFENSOR
	/// (vulto, anel de choque, membro que apara) e um corpo preso na propria cinematica nao esta
	/// desviando nem aparando nada; anunciar um deles seria contar uma historia falsa pra zona inteira.
	/// Nao nasceu pacote novo, nao nasceu efeito novo, e ninguem alem de quem socou ve a linha.
	///
	/// A VARREDURA SO ACONTECE NO SOCO QUE JA SAIU VAZIO -- e ela custa uma volta na zona, com o mesmo
	/// crivo de alcance e de ALTURA do <see cref="AlvoNaFrente"/> que acabou de recusar o corpo. Somar
	/// um crivo diferente aqui faria a mensagem aparecer pra quem nem estava com ele na frente.
	/// =========================================================================================================================
	/// </summary>
	private void AvisarQueOAlvoEstaEmCena(ServerPlayer a)
	{
		long agora = NowMs();
		if (agora < a.AvisoDeCenaMs) return;

		foreach (ServerPlayer o in ZoneList(a.Zone.Hash))
		{
			if (o == a || EhCadaver(o) || o.Combate == null || !EmCena(o)) continue;
			if (!AlcancaPelaAltura(a, o)) continue;
			if (!MeleeArea.NoAlcance(a.Pos, a.Facing, o.Pos)) continue;

			a.AvisoDeCenaMs = agora + MsEntreAvisosDeCena;
			Avisar(a, $"seu golpe atravessa {o.NomeVisto}: a transformação o envolve, e nada o alcança.");
			return;
		}
	}

	/// <summary>
	/// Quanto tempo entre duas dessas mensagens pro mesmo atacante. Tres segundos: longo o bastante
	/// pra nao virar enxurrada num soco de 3 Hz, curto o bastante pra quem chegou no meio da cena
	/// ainda receber a explicacao antes de desistir.
	/// </summary>
	private const long MsEntreAvisosDeCena = 3000;

	/// <summary>
	/// ============================ "APERTEI E NAO SAIU NADA" -- O OUTRO SILENCIO DO SOCO ============================
	/// O `Atacar` recusava o golpe na PRIMEIRA linha e voltava sem uma palavra. Enquanto as recusas eram
	/// "morto", "nocauteado" e "recarga", isso estava certo: as tres o jogador ve na tela (o corpo esta
	/// no chao) ou sente no ritmo (a cadencia e a mesma sempre).
	///
	/// As outras duas nao aparecem em lugar nenhum, e sao justamente as que o dono descreveu:
	///
	///   * ARREMESSADO -- o corpo esta voando pelo golpe pesado do outro. O cliente ja o desenha
	///     deitado, mas ate agora ele TAMBEM aceitava o soco: saia animacao e assobio de punho no ar,
	///     e nenhuma mensagem. Le como "meus socos nao acertam ele";
	///   * ATORDOADO -- a faixa `Cambaleia` do <see cref="Empurrao"/> (forca entre metade do limiar e
	///     o limiar) vira 1,0 s de `Stun`, e `Stun` **nao viaja pro cliente**: nao ha campo de
	///     atordoamento no `Protocol`. Um segundo inteiro em que apertar a tecla nao produz nem o som
	///     do soco no ar. Era o unico estado 100% mudo do combate.
	///
	/// UMA LINHA DE TEXTO, SO PRA QUEM APERTOU, com o mesmo freio de tres segundos do aviso de
	/// cinematica -- e pelo mesmo motivo: a tecla sai a 3 Hz. Nao nasceu pacote nem efeito novo.
	///
	/// SO PRA GENTE (`EhPessoa`): o `Atacar` da IA passa por aqui a 30 Hz, e explicar a um NPC por que
	/// ele nao socou seria varrer a zona pra escrever num `Peer` nulo.
	/// ==============================================================================================================
	/// </summary>
	private void ExplicarPorQueNaoSai(ServerPlayer a)
	{
		if (a.Peer == null) return;

		// NO EMBATE NAO SE EXPLICA NADA. O `Comecar` do Zanzo Clash trava o corpo com um `Stun` do
		// tamanho da cena inteira (e de proposito: la quem manda no lugar dele e o servidor), entao sem
		// esta linha o jogador que apertasse espaco no meio do embate leria "seu corpo ainda nao se
		// recompos do ultimo golpe" -- uma explicacao verdadeira sobre o campo e falsa sobre o mundo.
		if (_emEmbate.ContainsKey(a.Id)) return;

		string? razao =
			a.TiquesDeVoo > 0 ? "o golpe te jogou longe: seu corpo ainda está no ar."
			: a.Combate.Stun > 0 ? "seu corpo ainda não se recompôs do último golpe."
			: null;   // morto, nocauteado ou em recarga: isso a tela e o ritmo ja contam

		if (razao == null) return;

		long agora = NowMs();
		if (agora < a.AvisoDoCorpoMs) return;
		a.AvisoDoCorpoMs = agora + MsEntreAvisosDeCena;
		Avisar(a, razao);
	}

	/// <summary>
	/// MARCAR ALGUEM. Zero limpa a mira.
	///
	/// ============================ ISTO ESTAVA DENTRO DO `switch` DO DESPACHO ============================
	/// A validacao ("so vale mirar em quem existe e esta na MESMA zona -- o resto e cliente
	/// inventando") era duas linhas soltas no `case Protocol.C2S.Alvo`. Enquanto so o pacote mirava,
	/// tanto fazia; a partir do momento em que a IA tambem mira -- e ela mira pra poder atirar de
	/// longe --, ou a regra vira funcao ou ela vira DUAS regras, e a segunda e sempre a mais frouxa.
	///
	/// Continua sendo o mesmo funil pros dois lados: `Handle` chama isto, `AplicarComando` chama
	/// isto, e nao ha uma terceira escrita em `AlvoId` no servidor inteiro fora do auto-limpar do
	/// <see cref="Marcado"/>.
	/// ==============================================================================================
	/// </summary>
	private void Mirar(ServerPlayer quem, int alvo) =>
		quem.AlvoId = CorpoNaMinhaZona(quem, alvo) != null ? alvo : 0;

	/// <summary>
	/// UM CORPO DA MINHA ZONA, POR ID -- a resolucao que <see cref="Mirar"/> e <see cref="Marcado"/>
	/// dividem.
	///
	/// ============================ POR QUE NAO BASTA O `_players` ============================
	/// Porque nem todo corpo que existe num lugar e um corpo SIMULADO. O corpo largado por quem esta
	/// meditando (ou ao leme de uma nave) vive so na `ZoneList` -- ele fica fora do `_players` de
	/// proposito, senao a ficha dele, que e a MESMA do dono, seria tiqueada duas vezes (ver
	/// `GameServer.CorpoLargado.cs`).
	///
	/// Sem esta segunda perna, marcar alguem que esta meditando simplesmente nao funcionaria: o
	/// pacote seria recusado como "cliente inventando" e o corpo parado seria o unico alvo do jogo
	/// em que a mira nao pega. E marcar e justamente o que se faz antes de acertar alguem que nao se
	/// mexe.
	///
	/// O DICIONARIO VEM PRIMEIRO porque ele responde por todo mundo menos esses; a varredura da zona
	/// e a excecao, e ela custa uma volta so -- quem falha nas duas some da mira na mesma chamada
	/// (ver o auto-limpar do `Marcado`), entao nao ha varredura repetida por tique.
	/// ====================================================================================
	/// </summary>
	private ServerPlayer? CorpoNaMinhaZona(ServerPlayer quem, int id)
	{
		if (id == 0) return null;
		if (_players.TryGetValue(id, out ServerPlayer? o))
			return o != quem && o.Zone.Hash == quem.Zone.Hash ? o : null;

		foreach (ServerPlayer b in ZoneList(quem.Zone.Hash))
			if (b.Id == id && b != quem) return b;
		return null;
	}

	/// <summary>
	/// O ALVO MARCADO, se ainda valer a pena. Devolve nulo quando ninguem foi marcado, quando o
	/// marcado saiu da zona (e ai a marca cai) ou quando ele esta intocavel agora (e ai ela FICA) --
	/// e o combate volta a escolher pelo cone, sozinho.
	/// </summary>
	private ServerPlayer? Marcado(ServerPlayer a)
	{
		if (a.AlvoId == 0) return null;
		// O CADAVER CONTINUA MARCADO (dono, 2026-09-05: "corpos mortos ainda sao corpos de personagem"): quem
		// marcou alguem e o matou pode continuar batendo no corpo. A marca so cai quando o corpo SOME da zona
		// (enterrado, desfeito, ou a alma que viajou pro Outro Mundo -- o cadaver que fica e OUTRO id).
		if (CorpoNaMinhaZona(a, a.AlvoId) is not { } o)
		{
			a.AlvoId = 0;   // limpa sozinho: quem sumiu da zona nao fica preso na mira pra sempre
			return null;
		}
		// (dono, 2026-10-24) O INTOCAVEL NAO SOLTA A MARCA -- *"se alguem tiver com lock in em vc e vc se transformar entrando na
		// cinematica o lock in buga mas ainda mostra q ta lockado"*. Ela era apagada aqui, CALADA: a tela de quem marcou nao fica sabendo
		// (nao ha pacote pra isso), continuava com o anel no corpo, e travar de novo nele nem saia do cliente -- o `SendAlvo` recusa o id
		// que ele acha que ja e o alvo. Intocavel e sempre um estado de passagem (a cena, os pedacos do Majin, a carencia de quem renasce,
		// a larva enterrada, o leme, o corpo possuido): o golpe DESTE instante volta ao cone, e o marcado volta a ser o alvo quando o
		// estado passa. A marca so cai quando o corpo sai da zona -- e ai a tela tambem a solta (o corpo some dela).
		if (BarrarNaLiga412(o, a.Combate)) return null;
		if (o.Combate.Intocavel)
		{
			if (TravaCaiNoIntocavelDeTeste) a.AlvoId = 0;
			return null;
		}
		// A ALTURA VALE ATE PRO MARCADO, e este e o caso que mais precisava: marcar alguem e
		// depois subir dois andares nao pode virar um passe livre pra continuar socando de longe.
		// O alvo NAO e limpo -- ele volta a valer assim que os dois se emparelharem de novo.
		if (!AlcancaPelaAltura(a, o)) return null;
		return o;
	}

	/// <summary>DEFEITO INJETADO (`--escudoteste`, familia 10): o intocavel volta a apagar a marca de quem o marcou -- o jogo de antes. Falso em jogo, sempre.</summary>
	internal static bool TravaCaiNoIntocavelDeTeste;

	/// <summary>
	/// SOCO NO AR. Anuncia pra zona um golpe que nao achou ninguem -- e o que faz o corte do
	/// punho no vazio (`meleemiss1/2/3`) soar, pra quem soca e pra quem esta perto.
	///
	/// Vai por canal NAO CONFIAVEL: quem treina soca tres vezes por segundo, e reenviar um
	/// "nao aconteceu nada" e o tipo de trafego que nao vale um unico byte de garantia. Perder
	/// um custa um som.
	/// </summary>
	/// <summary>
	/// DEFEITO INJETADO (`--projetilteste`, familia 14): o relato do tiro volta a sair SEM o ponto do
	/// impacto -- e a faisca volta pro meio do raio, a foto do dono. Falso em jogo, sempre.
	/// </summary>
	internal static bool FaiscaNoMeioDeTeste;

	private void AnunciarSocoNoAr(ServerPlayer a, bool zanzo = false, bool investiu = false)
	{
		var e = new Protocol.HitEvent
		{
			Atacante = a.Id, Alvo = 0, Desfecho = (byte)Desfecho.Errou,
			Nivel = 1, Golpe = GolpeDesenhadoDe(a), Membro = "", Investiu = investiu,
		};
		var w = Protocol.Begin(Protocol.S2C.Hit);
		e.Write(w);

		foreach (ServerPlayer o in ZoneList(a.Zone.Hash))
			o.Peer?.Send(w, Protocol.ChannelState, DeliveryMethod.Unreliable);
	}

	/// <summary>
	/// Conta o golpe pra zona. Os DOIS ENVOLVIDOS recebem o dano; quem so assistiu recebe o
	/// evento sem numero -- ve o impacto e ouve o som, mas nao le a ficha alheia.
	/// </summary>
	/// <param name="zanzo">
	/// Houve imagem remanescente. PADRAO FALSO porque o vulto e da INVESTIDA do soco pesado, e
	/// golpe de tecnica (as quatro chamadas de `Tecnicas.G2/G3`) nao investe -- ele acontece de
	/// onde o corpo ja estava. Deixar o padrao aqui evita que cada tecnica nova tenha que decidir
	/// sobre um efeito que nao e dela.
	/// </param>
	/// <param name="ponto">
	/// ONDE O IMPACTO ACONTECEU, quando nao e entre os dois corpos -- o tiro (`Feixe.PontoDoImpacto`). Nulo =
	/// o golpe e corpo a corpo, e a faisca estoura no meio dos dois, como sempre. Ver `HitEvent.Ponto`.
	/// </param>
	private void AnunciarGolpe(ServerPlayer a, ServerPlayer d, GolpeResultado r, int nivel, bool zanzo = false,
							   bool investiu = false, Vec2? ponto = null)
	{
		GolpeSaga417(a, d, r.Perda417);
		var cheio = new Protocol.HitEvent
		{
			Atacante = a.Id, Alvo = d.Id, Desfecho = (byte)r.Desfecho,
			Nivel = (byte)Math.Clamp(nivel, 1, 3), Golpe = GolpeDesenhadoDe(a),
			// DE ONDE O SOCO SAIU. `a.Pos` aqui ja e o destino do arranque -- e essa a coordenada
			// com que o golpe FOI resolvido, e e ela que o desenho precisa. Ver `HitEvent.PosAtacante`.
			PosAtacante = a.Pos,
			TemDano = true, Dano = (float)r.Dano, Membro = r.Membro,
			Quebrou = r.Quebrou, Decepou = r.Decepou, Nocauteou = r.Nocauteou, Morreu = r.Morreu,
			Rabo = r.RaboArrancado, Investiu = investiu,
			// A ESQUIVA E DO OUTRO: quem se desviou e quem deixa o vulto.
			//
			// SO NA ESQUIVA ATIVA, e e onde o DM poe o gate: o `haszanzo` aparece UMA vez no ramo de
			// esquiva, no combo dodge (`CombatMovement.dm:298`), e nao na esquiva por velocidade
			// (`:286`, gated so por `!block_ok`). A esquiva por velocidade continua tendo a TROCA DE
			// CORPO -- e o `flick('Zanzoken.dmi', M)`, que o cliente faz com `EsquivaZanzoken.Trocar`
			// pra todo mundo. O que este campo liga e o VULTO DO CORPO (a foto das quatro camadas),
			// caro demais pra nascer em cada soco desviado de uma troca inteira.
			ZanzoEsquiva = r.EsquivaAtiva && UsaAMiragem(d),
			TemPonto = ponto != null && !FaiscaNoMeioDeTeste,
			// RELATIVO A QUEM APANHOU -- ver `HitEvent.Ponto`.
			Ponto = ponto is { } absoluto ? absoluto - d.Pos : default,
		};
		Protocol.HitEvent magro = cheio;
		magro.TemDano = false;

		var wCheio = Protocol.Begin(Protocol.S2C.Hit); cheio.Write(wCheio);
		var wMagro = Protocol.Begin(Protocol.S2C.Hit); magro.Write(wMagro);

		// A BANCADA ESCUTA OS DOIS FIOS, e nao a struct. Ver `EscutaDeGolpes`: a pergunta da
		// `--pecateste` e sobre o que a PLATEIA recebe, e ler `cheio.Decepou` responderia sobre a
		// variavel do servidor -- que e verdadeira mesmo se o `Write` deixar o bit pra tras.
		EscutaDeGolpes?.Add((true, wCheio.CopyData()));
		EscutaDeGolpes?.Add((false, wMagro.CopyData()));

		foreach (ServerPlayer o in ZoneList(a.Zone.Hash))
		{
			// Pros DOIS envolvidos o relato e confiavel: perder o pacote que diz "voce perdeu
			// o braco" nao e opcao. Pra quem so assiste vai sem garantia -- e uma piscada e um
			// som, e reenviar isso pra uma zona cheia de gente e o tipo de trafego que derruba
			// servidor.
			if (o == a || o == d)
				o.Peer?.Send(wCheio, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
			else
				o.Peer?.Send(wMagro, Protocol.ChannelState, DeliveryMethod.Unreliable);
		}

		// A PECA NAO SAI DAQUI. Ela JA SAIU: o `LopLimb` de dentro do resolvedor avisou o
		// `AoDecepar`, e o `SoltarPecas` (`GameServer.Pecas.cs`) a pos no chao ANTES deste relato --
		// que e a ordem do original (`SpawnLop` em `mobparts_logic.dm:110`, o jato so em `:119`).
		// Havia aqui um `SoltarPecas(d, r)` lendo uma lista que so o soco preenchia; foi por isso que
		// as amputacoes por tecnica nunca puseram peca no chao.
	}

	// =====================================================================
	// `--diaggolpe`: A CONTA DO SOCO, EM VOZ ALTA
	// =====================================================================
	/// <summary>
	/// Liga o relato de cada soco no console do servidor. Ver <see cref="ExplicarGolpe"/>.
	/// </summary>
	private bool _diagGolpe;

	/// <summary>
	/// POR QUE O SOCO NAO PEGOU NINGUEM -- a diferenca que o jogador nao consegue ver.
	///
	/// ============================ DOIS ERROS QUE PARECEM UM ============================
	/// Um soco pode falhar de dois jeitos completamente diferentes, e o cliente desenha os dois
	/// igual (o mesmo som de vento):
	///
	///   * ERRO DE GEOMETRIA -- nao havia ninguem no alcance nem no cone. E o que este metodo
	///     relata. Se acontece logo depois de uma investida, ha algo errado: a investida para a
	///     um tile do alvo, bem dentro do alcance do soco.
	///   * ERRO DE PONTARIA -- havia alguem, e o sorteio de `CombatMath.Pontaria` falhou. Isso e
	///     mecanica, nao defeito, e sai pelo outro relato (`ExplicarGolpe`).
	///
	/// O dono relatou "mesmo dando o tp de soco o hit n pega". Sem separar os dois, nao da pra
	/// saber se a queixa e de uma hitbox furada ou da taxa de acerto do personagem dele.
	/// ===================================================================================
	/// </summary>
	private void ExplicarSocoNoAr(ServerPlayer a, bool investiu)
	{
		// QUEM ESTAVA POR PERTO, e por que cada um ficou de fora. Sem isto o relato diria so
		// "nao achei ninguem", que e a pergunta e nao a resposta.
		var perto = new List<string>();
		foreach (ServerPlayer o in ZoneList(a.Zone.Hash))
		{
			if (o == a || EhCadaver(o)) continue;
			Vec2 d = o.Pos - a.Pos;
			float dist = d.Length;
			if (dist > 200) continue;
			double ang = MeleeArea.Angulo(MeleeArea.Frente(a.Facing), d);
			perto.Add($"{o.Name} a {dist:0} px, {ang:0}° do olhar"
					  + $" ({(dist <= CombatKnobs.Alcance ? "no alcance" : "LONGE")},"
					  + $" {(ang <= CombatKnobs.MeioAnguloCone ? "no cone" : "FORA do cone")})");
		}

		GD.Print($"[golpe] {a.Name} socou o AR{(investiu ? " DEPOIS DE INVESTIR" : "")}"
				 + $" | olhando {a.Facing} | alcance {CombatKnobs.Alcance:0} px, cone ±{CombatKnobs.MeioAnguloCone:0}°"
				 + (perto.Count > 0 ? $" | por perto: {string.Join(" ; ", perto)}" : " | ninguem por perto"));
	}

	/// <summary>
	/// A CONTA DO GOLPE QUE ACHOU ALGUEM: quem, quanto, e de onde saiu o numero.
	///
	/// ============================ POR QUE ISTO EXISTE ============================
	/// O dono relatou um admin dando "+100 de dano" com apenas ~10 pontos de diferenca de BP.
	/// Com BP parelho a formula rende uns 3 de dano por soco -- pra chegar a 100 falta um fator
	/// de mais de trinta, e ele tem que estar em ALGUM dos termos.
	///
	/// O suspeito de sempre e o `BpModulus`, que e a RAZAO entre os dois BP EXPRESSOS e nao tem
	/// teto: nocaute derruba o expresso pra um decimo do BP base, invisibilidade o trava em 5, e
	/// um defensor com expresso zerado devolve 999 de multiplicador. Nenhuma dessas tres coisas
	/// aparece na tela de quem esta apanhando, e todas produzem exatamente o que foi relatado.
	///
	/// Por isso o relato imprime os dois BP expressos e o multiplicador SEPARADOS do dano final:
	/// com essas tres colunas na frente, o fator de trinta ou esta ali ou nao esta em lugar nenhum.
	/// =============================================================================
	/// </summary>
	private void ExplicarGolpe(ServerPlayer a, ServerPlayer d, GolpeResultado r, double angulo, bool investiu)
	{
		double bpA = a.Ficha.expressedBP, bpD = d.Ficha.expressedBP;
		GD.Print($"[golpe] {a.Name} -> {d.Name}: {r.Desfecho}, dano {r.Dano:0.##}"
				 + $" | BP expresso {bpA:N0} vs {bpD:N0} (razao x{CombatMath.BpModulus(bpA, bpD):0.##})"
				 + $" | BP base {a.Ficha.BP:N0} vs {d.Ficha.BP:N0}"
				 + $" | physoff {a.Ficha.Ephysoff:0.##} vs physdef {d.Ficha.Ephysdef:0.##}"
				 + $" | tecnica {a.Ficha.Etechnique:0.##}"
				 + $" | angulo {angulo:0}° | dist {(d.Pos - a.Pos).Length:0} px"
				 + $"{(investiu ? " | investiu" : "")}"
				 + $"{(d.Ficha.KO ? " | ALVO NOCAUTEADO" : "")}"
				 + $"{(d.Ficha.isconcealed ? " | ALVO INVISIVEL (expresso travado)" : "")}"
				 + $"{(a.Ficha.isconcealed ? " | EU INVISIVEL (expresso travado)" : "")}"
				 + $" | admin {(EhAdmin(a) ? "sim" : "nao")}");
	}

	// =====================================================================
	// PASSAGEM DE TEMPO
	// =====================================================================
	/// <summary>
	/// Roda a cada tick do servidor (30 Hz): cronometros de recarga, atordoamento, guarda,
	/// saida do nocaute e o renascimento de quem morreu.
	/// </summary>
	private void TickCombate(double dt)
	{
		MandarOsFinsDeCombate();   // (2026-12-12, o pedido 367) os abates do quadro anterior, ja depois dos `S2C.Hit` deles
		long agora = NowMs();
		foreach (ServerPlayer pl in _players.Values)
		{
			// ============================ NINGUEM PODE NASCER DENTRO DESTE LACO ============================
			// **A REGRA, PRA QUEM ESCREVER UM CAMINHO NOVO AQUI DENTRO:** nada chamado de dentro deste
			// `foreach` pode PÔR UM CORPO NOVO no `_players` -- nem direto, nem cinco chamadas abaixo. Quem
			// nasce, nasce depois do laco. (Este comentario mora DENTRO do corpo de proposito: assim o
			// `foreach` acima continua na linha 1203, que e a que o rastro abaixo aponta.)
			//
			// E O PERIGO E O CONTRARIO DO QUE PARECE. Desde o .NET Core 3.0 o `Dictionary.Remove` **nao**
			// incrementa a versao da colecao: TIRAR alguem daqui no meio da varredura e legal. Quem
			// invalida o enumerador e a INSERCAO DE CHAVE NOVA -- e ela estoura no `MoveNext` seguinte,
			// mesmo quando o corpo inserido nasceu do ULTIMO da enumeracao. Ou seja: e deterministico,
			// nao e corrida, e nao adianta "testar com um jogador so".
			//
			// JA ACONTECEU, E CUSTOU O SERVIDOR INTEIRO. O caminho era
			// `VenceuOPrazoDaMorte` -> `PassoDaMorte` -> `IrProAlem` -> `DeixarOCadaver` -> `PorNoMundo`,
			// que punha o CADAVER no `_players` (e o tirava na linha seguinte, o que enganava a leitura:
			// "insere e remove" parece um no-op e nao e). Toda morte de jogador derrubava o tique com:
			//
			//     System.InvalidOperationException: Collection was modified; enumeration operation may not execute.
			//        at System.Collections.Generic.Dictionary`2.ValueCollection.Enumerator.MoveNext()
			//        at Jandirus.Server.GameServer.TickCombate(Double dt) in Server\GameServer.Combat.cs:line 1203
			//        at Jandirus.Server.GameServer.Tick() in Server\GameServer.cs:line 4742
			//        at Jandirus.Server.GameServer._Process(Double delta) in Server\GameServer.cs:line 3118
			//
			// (O RASTRO E O DO RELATO, LETRA POR LETRA, E POR ISSO NAO FOI CORRIGIDO. As duas ultimas
			// linhas ja envelheceram -- o `GameServer.cs` cresceu e hoje as mesmas chamadas sao a 4763 e
			// a 3131. So a PRIMEIRA e mantida viva de proposito: o `foreach` acima **continua** na 1203,
			// e e por isso que este comentario mora dentro do corpo do laco. Reproduzido nesta forma
			// pela `--tiquedamorte` com o defeito injetado de volta.)
			//
			// E o estrago nao era "um jogador perde um tique": o `TickCombate` e a PRIMEIRA chamada do
			// `Tick()`, entao os ~60 subsistemas depois dele (fichas, projeteis, feridas, buffs, cadaveres,
			// vacuo, gravidade, esferas, sagas, conquista, ceu, curandeiros...) **e o snapshot por zona**
			// deixavam de rodar naquele quadro -- a zona inteira congelava no instante exato da morte, que
			// e justamente quando todo mundo esta olhando.
			//
			// POR QUE NAO HA UM `ToArray()` AQUI: copiar mascararia o defeito em vez de fecha-lo (o corpo
			// do laco continuaria podendo nascer gente no meio, so que calado) e pagaria uma matriz por
			// tique a 30 Hz sobre TODOS os corpos do mundo -- a mesma conta de lixo que o comentario de
			// `MandarCorpo`, mais abaixo, ja explica por que este laco nao paga.
			//
			// E A SAIDA CERTA JA E O IDIOMA DA CASA, em duas filas que vivem logo abaixo: `_npcsPraTirar`
			// (corpo sem dono que SAI) e `_acordar`/`TickDeQuemVolta` (quem estava fora do corpo e VOLTA).
			// Um caminho novo que precise mexer no `_players` copia o padrao delas: **so enfileira aqui, e
			// aplica depois do `foreach`**.
			// ==========================================================================================
			CombatState c = pl.Combate;
			if (c == null) continue;

			// QUEM ESTA FORA DO CORPO ainda tem corpo pra onde voltar? Ver `BordasDeQuemEstaFora`:
			// caiu, morreu, ou o corpo sumiu do mundo -- as tres respostas sao "acorda", nunca "fica
			// preso". So enfileira; quem tira do mundo e o `TickDeQuemVolta`, la embaixo.
			//
			// O CORPO LARGADO NAO PASSA POR ESTE LACO -- ele nao esta no `_players`, e nem poderia:
			// como ele aponta pra MESMA ficha do dono, ser tiqueado aqui regeneraria, alimentaria e
			// cronometraria o mesmo corpo duas vezes. Ver `GameServer.CorpoLargado.cs`.
			BordasDeQuemEstaFora(pl);

			bool eraKO = pl.Ficha.KO;
			c.Tick(dt);
			if (eraKO && !pl.Ficha.KO)
			{
				c.SincronizarVida();
				GD.Print($"[server] {pl.Name} levantou");
			}

			RegenerarPassivo(pl, dt);

			// VENCEU O PRAZO DA MORTE? A triagem inteira mora em <see cref="VenceuOPrazoDaMorte"/> --
			// tres grupos de corpo, tres destinos diferentes, e o argumento de cada um esta la.
			if (pl.Ficha.dead && agora >= pl.RelogioDaMorte) VenceuOPrazoDaMorte(pl);

			TickDoEstomago(pl, dt);

			// ============================ ESTES TRES SO EXISTEM PRA QUEM TEM TELA ============================
			// Eles "saem sozinhos quando nada mudou" -- mas so DEPOIS de montar a assinatura, e montar
			// custa: `MandarCorpo` aloca uma `List<ParteState>` de 15 itens, um `StringBuilder` e uma
			// string a cada tique; `MandarSkills` interpola outra. Pra um corpo sem `Peer` o
			// `Send` no fim ja era no-op (`pl.Peer?.`), entao tudo isso era lixo puro.
			//
			// Com um clone na mente isso nao aparecia. Com 151 habitantes aparece: a bancada mediu
			// **122 KB por tique** -- 3,7 MB/s pro coletor -- e o povoamento e quem passou a pagar.
			// A regra 0.4 e sobre o tempo do tique, e esta e a outra metade dela: lixo constante numa
			// sessao de horas vira pausa de coletor, e ninguem liga a pausa aos NPCs.
			// ==========================================================================================
			if (pl.Peer == null) continue;

			MandarCorpo(pl);       // barato: sai sozinho quando nada mudou
			MandarAtributos(pl);   // idem: atributo so muda quando se treina
			MandarSkills(pl);
		}

		// QUEM VOLTA PRO PROPRIO CORPO VOLTA AQUI, e nao no meio do golpe que o acordou: `MoveToZone`
		// mexe nas listas de duas zonas, e o `AlvoNaFrente`/`PresaDaFera` que levaram ate a agressao
		// estao percorrendo uma delas. E o mesmo motivo do `_npcsPraTirar` logo abaixo -- e por isso
		// fica ANTES do `return` dele, que so fala de NPC morto.
		TickDeQuemVolta();

		// E DEPOIS DELE, NUNCA ANTES. As duas filas podem vencer no mesmo tique, e a ordem e a regra:
		// a volta SECA (o soco no corpo real, o nocaute, a morte) ganha da onda -- quando isso
		// acontece, o que sobra aqui e so apagar a ondulacao da tela de quem ja voltou. Ver
		// `TickDaOndaDaMente`, que tambem esta aqui em cima do `return` de baixo pelo mesmo motivo
		// que o vizinho: ele mexe nas listas de duas zonas.
		TickDaOndaDaMente();

		// AS BORDAS DA ABSORCAO DO MAJIN, aqui pelo mesmo motivo dos dois de cima: soltar um absorvido
		// mexe nas listas de duas zonas e tira a imagem dele do `_players`. Ver `TickDoMajin`.
		TickDoMajin(dt);

		TirarOsNpcsMortos();
	}

	/// <summary>
	/// O DRENO DOS NPCs MORTOS DESTE TIQUE: o ultimo passo do <see cref="TickCombate"/>, FORA de todo laco sobre o
	/// `_players`. Virou metodo em 2026-10-15 pra a bancada do NPC absorvido (`--v030teste`) poder chama-lo -- a mesma
	/// linha, no mesmo lugar.
	/// </summary>
	private void TirarOsNpcsMortos()
	{
		if (_npcsPraTirar.Count == 0) return;
		foreach (ServerPlayer morto in _npcsPraTirar)
		{
			GD.Print($"[server] NPC '{morto.Name}' morreu em {morto.Zone.Name} e saiu do mundo");

			// ANTES DE REMOVER, e nao depois: quem cobra a reputacao precisa do `UltimoAgressor` e do
			// `RancorAte` deste corpo, e `RemoverNpc` o tira do `_players`. E este e o UNICO ponto por
			// onde toda morte de corpo sem dono passa -- ver `MorreuUmCorpoSemDono`.
			MorreuUmCorpoSemDono(morto);

			// ============================ O NPC TAMBEM DEIXA CORPO -- `mobDeath.dm:15` ============================
			// **O ORIGINAL CHAMA O MESMO `GenerateCorpse()`** que o jogador chama; a diferenca la e que o
			// mob do NPC nao viaja pro Enma, ele e deletado (`deleteMe()`). Aqui e igual, e por isso a
			// chamada fica NESTE laco: e ele o instante em que o corpo sem dono sai do mundo, exatamente
			// como o `IrProAlem` e o instante em que o do jogador sai.
			//
			// ANTES DO `RemoverNpc`, e a ordem importa pelo mesmo motivo do `MorreuUmCorpoSemDono` acima:
			// o cadaver copia POSICAO e APARENCIA deste corpo, e `RemoverNpc` o tira da `ZoneList` (a
			// posicao ainda estaria la, mas a apresentacao do corpo novo sairia depois do `PeerLeft` do
			// velho -- a mesma piscada que a ordem no `IrProAlem` evita).
			//
			// **E ELE ENTRA NO MESMO TETO POR ZONA** (`Cadaver.TetoPorZona`), que e onde este caminho
			// paga a propria conta: uma invasao de ondas mata dezenas de corpos, e sem o teto uma cidade
			// sitiada acumularia habitante morto ate o fim da sessao.
			// ==================================================================================================
			// (2026-10-15) O ABSORVIDO PELO MAJIN NAO DEIXA CORPO: ele sumiu dentro de outro (ver `DevorarPeloMajin`).
			if (!morto.SumiuAbsorvido) DeixarOCadaver(morto);

			RemoverNpc(morto);
		}
		_npcsPraTirar.Clear();
	}

	/// <summary>
	/// Os NPCs mortos deste tique. Lista de INSTANCIA e reusada (o `Clear` nao devolve a
	/// capacidade), pelo mesmo argumento do <see cref="_dirigidos"/>: alocar uma lista por tique
	/// num laco de 30 Hz e lixo constante pro coletor mesmo quando ela sai sempre vazia.
	/// </summary>
	private readonly List<ServerPlayer> _npcsPraTirar = [];

	/// <summary>
	/// O ESTOMAGO, na cadencia dele -- ver <see cref="Jandirus.Core.Stats.Nutricao"/>.
	///
	/// ============================ ELE NAO RODA NO TIQUE DO SERVIDOR ============================
	/// As constantes de digestao do original sao POR PASSADA de tres segundos, nao por segundo.
	/// Chamar isto a 30 Hz multiplicaria a digestao por noventa: o tanque esvaziaria em dois
	/// segundos e o vigor encheria no mesmo tempo -- os dois defeitos opostos de uma vez.
	///
	/// Por isso ha um acumulador por jogador. E a mesma disciplina do `_accumulator` do servidor:
	/// um sistema com relogio proprio guarda o relogio proprio.
	/// ===========================================================================================
	/// </summary>
	private readonly Dictionary<int, double> _relogioDoEstomago = [];

	/// <summary>Quanto dano de fome ja se acumulou, por jogador. Ver `Nutricao.DanoDaFome`.</summary>
	private readonly Dictionary<int, double> _fomeAcumulada = [];

	private void TickDoEstomago(ServerPlayer pl, double dt)
	{
		// (2026-10-24) O VIGOR NO FUNDO PESA NO PODER: a linha do `CheckNutrition` que faltava (`StaminaDrain.dm:40`), fora da passada
		// de 3 s e so de jogador (o `if(client)` de la) -- ver `Nutricao.FolegoNoPoder`.
		if (EhJogador(pl)) Jandirus.Core.Stats.Nutricao.FolegoNoPoder(pl.Ficha);

		double relogio = _relogioDoEstomago.GetValueOrDefault(pl.Id) + dt;

		// O metabolismo acelera as passadas, e nao so aumenta o tanque: quem digere rapido come
		// mais vezes por minuto. E o `spawn(30 / Metabolism)` do DM.
		double intervalo = Jandirus.Core.Stats.Nutricao.SegundosPorPassada
						 / Math.Max(pl.Ficha.Metabolism, 0.1);
		if (relogio < intervalo) { _relogioDoEstomago[pl.Id] = relogio; return; }
		_relogioDoEstomago[pl.Id] = relogio - intervalo;

		Jandirus.Core.Stats.Nutricao.QueimarVigor(pl.Ficha);
		Jandirus.Core.Stats.Nutricao.Digerir(pl.Ficha);

		// PASSAR FOME MACHUCA, e o dano vai pelo mesmo caminho do combate -- espalhado pelo corpo.
		// NAO-LETAL: `SpreadDamage(abs(stamina) * stamina_accum)` (`StaminaDrain.dm:69`) cai no ramo nao-letal do DM. A fome
		// derruba, e nao deixa a cabeca zerada pro primeiro soco de alguem acabar o servico. Ver `Espalhar`.
		double acumulado = _fomeAcumulada.GetValueOrDefault(pl.Id);
		double dano = Jandirus.Core.Stats.Nutricao.DanoDaFome(pl.Ficha, ref acumulado);
		_fomeAcumulada[pl.Id] = acumulado;
		if (dano > 0) Espalhar(pl, dano, letal: false);   // ele ja sincroniza a vida

		// O BARRIGAO RONCA UMA VEZ, e nao a cada tres segundos. O `Hungry` da ficha e o que impede
		// o aviso de virar spam; ele so volta a zero quando o personagem come.
		// (2026-12-07, o pedido 314) O MORTO NAO OUVE: ele nao depende de comida (`Nutricao.Digerir`) -- o dono: *"la n tem comida"*.
		if (!pl.Ficha.dead && !pl.Ficha.Hungry && Jandirus.Core.Stats.Nutricao.TemFome(pl.Ficha))
		{
			pl.Ficha.Hungry = true;
			Avisar(pl, pl.Ficha.CurrentNutrition <= 0
				? "seu estômago ronca. Você precisa comer ALGUMA COISA."
				: "seu fôlego está no fim. Comer alguma coisa ajudaria.");
		}
	}

	/// <summary>
	/// A FICHA LENTA pro dono: os oito atributos e o que o menu (tecla P) mostra.
	///
	/// Mesma disciplina do corpo -- so sai quando MUDA. Atributo mexe quando se treina, e
	/// treinar leva minutos: mandar isto junto com a vida, cinco vezes por segundo, seria
	/// repetir o mesmo pacote milhares de vezes por sessao.
	/// </summary>
	private static void MandarAtributos(ServerPlayer pl)
	{
		Fighter f = pl.Ficha;
		// (2026-10-26) O MUNDO DO LUGAR, pra reputacao do povo dele (o pedido 106) -- nulo no espaco, num interior e no Outro Mundo. Pela
		// instancia porque este funil e estatico (a ficha da v030 o chama de um estatico), e o livro-caixa da reputacao e do mundo.
		GameServer? mundo = Instance;
		var planetaDaReputacao = mundo?.CorpoDaZona(pl.Zone);
		var a = new Protocol.AtributosState
		{
			PhysOff = (float)f.Rphysoff, PhysDef = (float)f.Rphysdef,
			KiOff = (float)f.Rkioff, KiDef = (float)f.Rkidef,
			Technique = (float)f.Rtechnique, KiSkill = (float)f.Rkiskill,
			Speed = (float)f.Rspeed, Esoteric = (float)f.Rmagiskill,
			Willpower = (float)f.Ewillpower, Stamina = (float)f.staminapercent,
			Idade = IdadeDoCorpo(pl),
			Tamanho = f.tamanhoDeAgora ?? f.tamanhoNosMods, TamanhoEscolhido = TamanhoEscolhido(pl),   // (2026-12-23, o pedido 482)
			MesesDaIdade = (byte)Math.Clamp(pl.MesesDaIdade, 0, 9),   // (2026-12-02, o pedido 281) o relogio da idade -- ver `GameServer.Calendario.cs`
			Raca = pl.Race,
			Classe = pl.Class,
			// (v0.3.0) o sangue do bio: a aba de aprendizado abre as arvores raciais das doadoras -- ver `SangueDoBio`
			Sangue = Jandirus.Core.Races.SangueDoBio.Texto(pl.Ficha),
			// (v0.3.0) a porcentagem guardada dos pesos -- o botao "Equipar (N%)". Ver `Fighter.pesoPct`.
			PesoPct = (byte)Math.Clamp(Math.Round(pl.Ficha.pesoPct), 0, 100),
			// (v0.3.0) O KAIO-KEN: a maestria (com o piso de quem o destrava), o ultimo multiplicador e se esta aceso -- o
			// `KaioPcnt` acima de 1 e o `if(usr.KaioPcnt != 1)` do DM. Ver `AtributosState.KaiokenMaestria`.
			KaiokenMaestria = (float)Math.Max(f.KaiokenMastery, Jandirus.Core.Skills.Kaioken.MaestriaInicial),
			KaiokenVezes = (byte)Math.Clamp(Math.Round(f.KaiokenVezes), 0, 100),
			KaiokenAceso = f.KaioPcnt > 1.0001,
			// (2026-10-17) AS SKILLS DOS KITS DE RACA: as que valem neste corpo e as que o sangue do bio da pra escolher -- os botoes das ativas e os
			// da escolha do DNA, na aba Skills. Ver `Races.SkillsRaciais`.
			SkillsRaciais = (uint)SkillsDoCorpo(pl),
			SkillsDoSangue = (uint)Jandirus.Core.Races.SkillsRaciais.DoSangue(f),

			// AINDA ZERO, e de proposito: nenhuma destas habilidades existe no port. Quem
			// acende cada bit e a etapa que trouxer o sistema -- a skill de Sense, o scouter,
			// o nav system. Enquanto estiver zerado, as abas correspondentes NAO aparecem, que
			// e exatamente a regra do original.
			// O NAV so existe NO ESPACO. Em terra firme um mapa estelar nao serve pra nada, e a
			// aba apareceria vazia -- e aba vazia ensina que o sistema nao funciona.
			// A CARTA ESTELAR VALE EM QUALQUER LUGAR -- ver `PoderesVisiveis`, que e quem explica.
			Poderes = (uint)PoderesVisiveis(pl),
			// O FIO CONTINUA FALANDO O MESMO NUMERO de sempre (o `IdRede` do catalogo e o inteiro
			// que o enum antigo tinha), entao cliente velho e save velho leem sem conversao.
			// A FERA E A FORMA DE AGORA. `Forma.Atual` volta a `base` quando o corpo vira Oozaru (o
			// `VirarFera` reverte a escada antes de vestir o macaco), entao a aba Formas dizia "normal"
			// com um macaco gigante na tela -- o dono viu (2026-09-06): "a aba de formas nao ta mostrando
			// a forma atual que eu to". O Oozaru mora fora da escada de proposito (nao se sobe pra ele
			// com a tecla C), mas pra quem le a ficha ele e a forma em uso, com maestria no mesmo livro.
			FormaAtual = Jandirus.Core.Forms.Catalogo.Rede(
				pl.Oozaru != Jandirus.Core.Forms.FormaOozaru.Nao ? Jandirus.Core.Forms.Oozaru.Id(pl.Oozaru) : pl.Forma.Atual),
			Maestrias = [.. pl.Forma.Maestria.Todas.Select(t => (Jandirus.Core.Forms.Catalogo.Rede(t.Id), (float)t.V))],
			Disciplina = (byte)(pl.UltraInstinct.Aprendida ? 1 : pl.PoderDaDestruicao.Aprendida ? 2 : 0),
			DiscReal = (float)(pl.UltraInstinct.Aprendida ? pl.UltraInstinct.Real : pl.PoderDaDestruicao.Real),
			DiscAtual = (float)(pl.UltraInstinct.Aprendida ? pl.UltraInstinct.Atual : pl.PoderDaDestruicao.Atual),
			DiscLigada = pl.UltraInstinct.Aprendida ? pl.UltraInstinct.Ligada : pl.PoderDaDestruicao.Ligada,

			// ============================ O MULTIPLICADOR DE TREINO, CALCULADO AQUI ============================
			// O numero sai do Core (`Fighter.MultiplicadorDeGanho`, o `bp_gain_mult()` do DM) e viaja
			// PRONTO. Os quatro pedacos ao lado sao so pra a frase entre parenteses da tela; o
			// `Esmagamento` e o aviso -- e tambem o campo pelo qual o cliente descobre que esta preso
			// no chao, sem precisar de um bit novo num `Estado` que ja nao tem bit livre.
			//
			// ELES ENTRAM NA FICHA LENTA e nao na rapida porque e exatamente esse o perfil: gravidade
			// so muda ao trocar de zona, peso so muda quando o jogador mexe nele, e a Sala so nas duas
			// travessias da porta. A assinatura logo abaixo garante que o pacote so sai quando algum
			// deles mexe de verdade.
			// ================================================================================================
			GanhoDeTreino = (float)f.MultiplicadorDeGanho(),
			VigorMult = (float)f.StamBPGainMod,
			IdadeMult = (float)f.GanhoDaIdade,   // (2026-12-02, o pedido 281) a pilula "Nx idade" do painel de ganho
			Gravidade = (float)Jandirus.Core.Stats.Esmagamento.Gravidade(f),
			// (2026-10-16) A ACLIMATACAO E PODER, e nao treino: o bonus do `gravFelt` (>= 1) -- a linha "Aclimatado" da aba de Formas.
			Aclimatacao = (float)Math.Max(f.gravBuff, 1),
			// (2026-10-23) A ASCENSAO, o `BPBoost` que o escritor dela poe (`GameServer.Ascensao.cs`) -- a linha "Ascensão" da aba de Formas.
			Ascensao = (float)f.BPBoost,
			// (2026-10-26) O KARMA E A REPUTACAO NO PLANETA DE AGORA -- o pedido 106 do dono: a linha "Karma" da aba Stats e o cartao "Reputação"
			// da aba World. A reputacao e da CONTA com o povo deste mundo (o livro-caixa `ReputacaoDe`); zero pra quem nunca fez nada aqui.
			Karma = (short)Math.Clamp(pl.Karma, short.MinValue, short.MaxValue),
			TemReputacao = planetaDaReputacao.HasValue,
			Reputacao = planetaDaReputacao is { } planeta && mundo != null ? (float)mundo.ReputacaoDe(planeta.Nome, pl.Conta) : 0f,
			PesoMult = (float)Math.Max(f.weight, 1),
			ZonaMult = (float)f.zoneGainMult,
			Esmagamento = (float)Jandirus.Core.Stats.Esmagamento.Razao(f),
			PesoKg = (float)f.Weighted,
			// (2026-10-18) QUAL PESO ESTA NO CORPO, e os degraus do corpo desde a fabrica -- o maximo e a arte de cada peso viajam no id
			// dele, na mochila. Ver `PesoDeTreino`.
			PesoVestido = f.pesoVestido,
			PesoDegrausDoCorpo = (byte)Jandirus.Core.Items.PesoDeTreino.DegrausDoCorpo(f.weight_cap_hw),
			// (2026-12-11, o pedido 361) O GANHO AUTOMATICO DOS PESOS, em decimos: o escolhido (0 = desligado) e o que o peso vestido da no
			// 100% nesta gravidade (0 sem peso) -- a mochila escreve com eles o botao e a escolha, no lugar. Ver `GameServer.ManterOPesoNoAlvo`.
			PesoAlvo = (byte)Math.Clamp(Math.Round(f.pesoAlvo * 10), 0, 255),
			PesoAlvoMax = (byte)Math.Clamp(DecimosDoPesoNoMaximo(f), 0, 255),

			// A SESSAO DA SALA DO TEMPO, na mesma ficha lenta e pelo mesmo criterio: ela muda de
			// fase tres vezes numa visita inteira, e os minutos so precisam de resolucao de MINUTO
			// (a assinatura logo abaixo os arredonda, senao este pacote sairia 30x por segundo pra
			// quem estivesse la dentro). Ver `GameServer.SalaSessao.cs`.
			SalaFase = FaseDaSalaPraTela(pl),
			SalaMinutos = (float)MinutosDaSalaPraTela(pl),

			// AS DEZENOVE PERICIAS DE KI, NA ORDEM DA TABELA DO FIO (`Protocol.PericiasDeKi`): a aba Ki as
			// desenha, e ate aqui nenhuma chegava ao cliente. Vao na ficha lenta porque e o mesmo perfil dos
			// vizinhos: um degrau de skill (ou um tiro que rendeu) por vez, nunca por quadro. A tabela e quem
			// diz a ordem -- ler a ficha aqui campo a campo seria a segunda lista que envelhece calada.
			Pericias = [.. Protocol.PericiasDeKi.Select(p => (float)p.Le(f))],
		};

		// assinatura grossa: 1% de resolucao por atributo. Sem isso o ruido de ponto flutuante
		// remandaria o pacote a cada tick.
		//
		// O GANHO ENTRA NELA COM UMA CASA SO (`0.#`), e a grossura aqui e mais importante que nas
		// outras linhas: ele carrega o `Egains` e o folego, que mudam por fracoes a cada tique. Com
		// resolucao fina, este pacote -- que existe justamente pra NAO sair 30x por segundo --
		// passaria a sair 30x por segundo pra qualquer um que estivesse treinando.
		string sig = $"{a.PhysOff:0.##}|{a.PhysDef:0.##}|{a.KiOff:0.##}|{a.KiDef:0.##}|"
				   + $"{a.Technique:0.##}|{a.KiSkill:0.##}|{a.Speed:0.##}|{a.Esoteric:0.##}|"
				   + $"{a.Willpower:0.##}|{a.Stamina:0.#}|{a.Poderes}|{a.Idade}|{a.MesesDaIdade}|{a.FormaAtual}|"
				   + $"{a.GanhoDeTreino:0.#}|{a.VigorMult:0.##}|{a.IdadeMult:0.##}|{a.Gravidade:0.#}|{a.Aclimatacao:0.##}|{a.Ascensao:0.##}|{a.PesoMult:0.##}|"
				   + $"{a.ZonaMult:0.#}|{a.Esmagamento:0.##}|{a.SalaFase}|{a.SalaMinutos:0}|{a.PesoKg:0}|{a.PesoVestido}|{a.PesoDegrausDoCorpo}|{a.Sangue}|{a.PesoPct}|{a.KaiokenMaestria:0.#}|{a.KaiokenVezes}|{a.KaiokenAceso}|{a.SkillsRaciais}|{a.SkillsDoSangue}|"
				   + string.Join(',', a.Maestrias.Select(m => $"{m.Forma}:{m.Pct:0.#}"))
				   // AS PERICIAS ENTRAM COM UMA CASA (`0.#`), pelo mesmo motivo do ganho de treino: sao os
				   // contadores da ficha, e os de tecnica sobem por fracao a cada tiro que rende. Com
				   // resolucao fina este pacote lento sairia 30x por segundo pra quem estivesse atirando.
				   + "|" + string.Join(',', a.Pericias.Select(p => p.ToString("0.#")))
				   + $"|{a.PesoAlvo}|{a.PesoAlvoMax}"   // (2026-12-11, o pedido 361) o ganho automatico dos pesos (decimos: inteiros, como a %)
				   + $"|{a.Tamanho}|{a.TamanhoEscolhido}"
				   + $"|{a.Karma}|{a.TemReputacao}|{a.Reputacao:0}";   // (2026-10-26) o karma e a reputacao: inteiros na tela, inteiros aqui
		if (sig == pl.SigAtributos) return;
		pl.SigAtributos = sig;

		// A BANCADA ESCUTA A FICHA QUE SAIU. Uma linha, nula em jogo, e pelo mesmo motivo das quatro
		// escutas do `GameServer.FormasTeste.cs`: pacote que saiu no fio nao volta, e a aba de formas
		// (que le a proficiencia das disciplinas) mora do outro lado dele. Ver `EscutaDeAtributos`.
		EscutaDeAtributos?.Add(a);

		var w = Protocol.Begin(Protocol.S2C.Atributos);
		a.Write(w);
		pl.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}


	// =====================================================================
	// O CORPO PRO DONO
	// =====================================================================
	/// <summary>
	/// Manda o estado de cada membro pro proprio jogador -- e o que alimenta o boneco de dano.
	///
	/// SO QUANDO MUDA. A assinatura e a mesma ideia do `last_sig` do original: com o corpo
	/// parado, isto e zero trafego; com a luta rolando, e um pacote de ~200 bytes por golpe
	/// que altera alguma coisa. Mandar 15 membros a 5 Hz por jogador seria desperdicio puro.
	/// </summary>
	private static void MandarCorpo(ServerPlayer pl)
	{
		if (pl.Combate == null) return;

		var partes = new List<Protocol.ParteState>(pl.Combate.Corpo.Partes.Count);
		var sb = new System.Text.StringBuilder();
		foreach (BodyPart p in pl.Combate.Corpo.Partes)
		{
			// (2026-12-18, o pedido 438) A ferida segue na ficha ate fechar. A silhueta ja sabe se o membro pode voltar.
			if (!ParteVaiPraTela(p)) continue;
			// ARREDONDA AO MAIS PROXIMO. O original usa duas contas diferentes e vale saber
			// qual e qual: o HP GERAL usa `round(x)` de um argumento, que no DM e PISO; a
			// porcentagem POR MEMBRO usa `round(x, 1)` de dois, que arredonda. E a de membro
			// que alimenta o boneco.
			byte v = (byte)Math.Clamp(Math.Round(p.Fracao * 100), 0, 100);
			partes.Add(new Protocol.ParteState { Nome = p.Nome, Vida = v, Decepado = p.Decepado, Perdido = p.Perdido });
			sb.Append(p.Decepado ? (p.Perdido ? 'P' : 'L') : (char)('0' + v / 4));   // 4% de resolucao: nao remanda por ruido
			// (2026-10-27, o pedido 127) ...MENOS NOS NUCLEOS, que vao com 1%: a barra VIDA do HUD e a pior deles (`Body.VidaQueDerruba`), e com o
			// degrau de 4% ela ficava parada em 23% com a cabeca ja a 20 -- a um ponto do desmaio.
			if (p.Papel == Vitalidade.Nucleo && !p.Decepado) sb.Append('.').Append(v % 4);
		}

		string sig = sb.ToString();
		if (sig == pl.CorpoEnviado) return;
		pl.CorpoEnviado = sig;

		var w = Protocol.Begin(Protocol.S2C.Corpo);
		w.PutCorpo(partes);
		pl.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	/// <summary>Este membro vai na ficha do dono? Todos, menos o perdido de vez ja cicatrizado. Ver <see cref="MandarCorpo"/>.</summary>
	internal static bool ParteVaiPraTela(BodyPart p) => !p.CicatrizouDeVez || Feridas.RaboPerdidoSangraPraSempreDeTeste;

	/// <summary>
	/// A FERIDA DO MEMBRO PERDIDO DE VEZ FECHA (dono, 2026-10-15) -- a 1 Hz, de relogio. Hoje so o rabo do Saiyajin que nao
	/// volta tem uma (`MarcarORaboPerdido`); fechada, ela sai da mascara de feridas e da ficha, e o dono le que cicatrizou.
	/// </summary>
	private void TickDaFeridaDoRabo(double dt)
	{
		foreach (ServerPlayer pl in _players.Values)
		{
			if (pl.Combate?.Corpo is not { } corpo) continue;
			foreach (BodyPart p in corpo.Partes)
			{
				if (!p.Perdido || !p.Decepado || p.FeridaAberta <= 0) continue;
				p.FeridaAberta = Math.Max(0, p.FeridaAberta - dt);
				if (p.FeridaAberta <= 0) AvisarSePessoa(pl, Jandirus.Core.Races.RaboDoSaiyajin.AvisoDaCicatriz);
			}
		}
	}

	// ============================ A CURA PASSIVA MUDOU DE CASA ============================
	// Ela era um `private const` daqui. Foi pra `CombatKnobs.RegenPorSegundo`, no Core, e a razao e
	// a regra 0.1 da especificacao: **e uma regra que decide resultado de jogo**, e agora ela decide
	// mais de um. O calor da estrela e calibrado CONTRA ela (o piso do dano existe pra ficar acima da
	// cura -- ver `CalorDaEstrela.FatorMinimo`), e a bancada do AssetPipeline precisa afirmar essa
	// desigualdade sem subir o Godot. Duas copias do 1,67 seriam duas copias que envelhecem separadas.
	// ==================================================================================

	/// <summary>
	/// O CADAVER: morto que ainda nao esta de pe no Outro Mundo -- o corpo dos 2 s no chao dos vivos
	/// (`Alem.MsNoChao`) e o do `Keep_Body`. E o UNICO morto que o combate e a cura pulam: ninguem o
	/// acerta (ele e a foto de como caiu), ninguem o mira, e ele nao regenera. O fantasma de pe
	/// (`ServerPlayer.MortoDePe`) e alvo, socador e paciente como um vivo -- `Death()` nao olha `dead`.
	/// </summary>
	private static bool EhCadaver(ServerPlayer o) => o.Ficha.dead && !o.MortoDePe;

	/// <summary>
	/// (2026-10-16) O MORTO QUE CONTA COMO CAIDO -- so o cadaver (<see cref="EhCadaver"/>). O dono: *"n tem zanzoclash nem colisao
	/// morto? deveria ter, unica restriçao de morto deveria ser zenkai o resto todo deveria ficar"*. Estas portas ainda liam o `dead`
	/// cru, de antes de o fantasma ficar de pe (e no Outro Mundo TODO MUNDO esta morto): o Zanzo Clash caia no tique seguinte, o preso
	/// nao se debatia nem sentia o aperto, mestre e aluno mortos nao se vinculavam, a Danca recusava, o estilo nao rendia maestria,
	/// ninguem nadava, estudava nem virava Oozaru. O que continua do morto e o que e da MORTE: o Zenkai (que nao paga a quem esta
	/// morto), o Outro Mundo e as saidas dele (o Enma, o passe, a transmissao de 5 s) e o reviver.
	/// Com o defeito injetado, o `dead` cru de antes.
	/// </summary>
	private static bool CaidoPelaMorte(ServerPlayer p) => MortoComoCadaverDeTeste ? p.Ficha.dead : EhCadaver(p);

	/// <summary>
	/// DEFEITO INJETADO (`--v030teste` MZ): as portas do adendo 18 voltam a ler o `dead` cru -- o fantasma de pe tratado como
	/// cadaver, o jogo de antes. Lido pelo <see cref="CaidoPelaMorte"/>. Falso em jogo, sempre.
	/// </summary>
	internal static bool MortoComoCadaverDeTeste;

	/// <summary>
	/// QUEM LOGA MORTO JA VIAJOU? -- o palpite do login, pelo lugar: no Outro Mundo, ou entre os vivos com o passe do Enma
	/// (v0.3.0, `ServerPlayer.EmVisita`: o morto que ANDA no mundo dos vivos, que o comentario do login esperava). O
	/// cadaver que deslogou caido no mundo dos vivos nao.
	///
	/// (2026-12-10, o pedido 374) NEM O CADAVER DE CHEFE NO ALEM (`ServerPlayer.ChefeQueNaoViraFantasma`): ele nasce morto pelo
	/// `DeixarOCadaver`, passa por aqui, e ganhava a aureola e o relogio trancado de quem ja viajou -- o Kid Boo do Ceu de aureola.
	/// </summary>
	private static bool JaViajouAoEntrar(ServerPlayer pl) => (Alem.EhOAlem(pl.Zone) || pl.EmVisita) && !pl.ChefeQueNaoViraFantasma;

	/// <summary>DEFEITO INJETADO (`--alemteste`): a regeneracao volta a pular TODO morto -- a prova do fantasma tem que ficar vermelha.</summary>
	internal bool MortoNaoRegeneraDeTeste;

	/// <summary>
	/// REGENERACAO PASSIVA: so fora de combate, e so pra quem nao esta morto. Enquanto a tag de
	/// luta esta no ar o corpo nao se recupera -- senao ninguem perde nunca.
	///
	/// ============================ POR QUE ISTO VIROU FUNCAO ============================
	/// Eram cinco linhas soltas dentro do <see cref="TickCombate"/>. Elas sairam de la quando a
	/// estrela passou a queimar, e o motivo e medido: o dano do sol e de 3,0 a 80 por segundo e a
	/// cura e de 1,67 -- ou seja **a cura e um TERCO do dano no caso mais leve**, e o piso de
	/// <see cref="Jandirus.Core.World.CalorDaEstrela.FatorMinimo"/> so faz sentido contra ela.
	///
	/// Uma bancada que medisse "quanto tempo o corpo aguenta dentro do sol" sem regeneracao mediria
	/// outro jogo. E copiar as cinco linhas pra dentro da bancada seria justamente o "atalho
	/// paralelo" que a regra 0.7 recusa: testaria a copia, e no dia em que a cura mudasse aqui, a
	/// bancada continuaria verde medindo a cura antiga. Uma casa so, dois chamadores.
	/// ==============================================================================
	/// </summary>
	private void RegenerarPassivo(ServerPlayer pl, double dt)
	{
		CombatState? c = pl.Combate;
		// SO O CADAVER FICA DE FORA. O `pl.Ficha.dead` cru trancava tambem o fantasma do Outro Mundo,
		// que e o que o dono viu: *"morto a regeneracao nunca acontece (...) nunca recupera os membros
		// feridos igual acontece quando esta vivo e fora de combate"*. O cadaver dos 2 s e a foto de
		// como caiu e nao cura; o fantasma de pe cura pelas MESMAS regras do vivo (`Regeneracao`).
		if (c == null || EhCadaver(pl) || (MortoNaoRegeneraDeTeste && pl.Ficha.dead)) return;

		// ============================ AS TRES GUARDAS QUE SAIRAM DAQUI, E PRA ONDE FORAM ============================
		//   * `pl.Ficha.KO` -- SAIU. Com o nocaute virando o coma do DM, e a cura que decide a hora de
		//     levantar; um corpo que nao regenera caido nao acorda nunca. Ver `CombatState.Tick`.
		//   * `c.EmCombate > 0` -- foi pra dentro do `Regeneracao.PodeCurar`, porque **ela nao vale pra
		//     todo mundo**: o `fastRegen` do genoma a dispensa (`(!combatTag || fastRegen)`,
		//     `Injuries.dm:251/290/293`). E literalmente o pedido do dono -- so quem tem o eixo cura no
		//     meio da briga -- e escrito no unico lugar do port que decide isso.
		//   * `HP >= 99.99` -- foi pra dentro do canal 2 (`Regeneracao.TaxaEspalhada`), que e o unico
		//     que a tem no original. Aqui em cima ela apagava o canal do MEMBRO: um corpo com media 100
		//     e um dedo quebrado nao costurava o dedo.
		// E entrou uma que nao existia: `has_regen_energy()` (fome + vigor), tambem dentro do `PodeCurar`.
		// ======================================================================================================
		// (2026-10-24) COM O KAIO-KEN ACESO, CADA MEMBRO PARA DE SE COSTURAR NO RITMO DELE -- ver `KaiokenParaACosturaG2`.
		Regeneracao.Resultado r = Regeneracao.Tique(
			c.Corpo, c.Corpo.Regen, pl.Ficha, c.EmCombate > 0, ref c.BufferDeMembro, dt, _rng, KaiokenParaACosturaG2(pl));

		if (!r.Curou && r.MembroDeVolta == null) return;
		c.SincronizarVida();

		if (r.MembroDeVolta == null) return;

		// O MEMBRO QUE VOLTOU SOZINHO -- so racas de `canheallopped` chegam aqui (Majin, Bio, Kai,
		// Meta, Tsujin, Yardrat). Mexe no rabo, entao o ritmo de treino do Saiyajin tem que ser
		// reavaliado pelo mesmo funil que a skill ativa usa.
		AjustarGanhoDoRabo(pl);
		pl.CorpoEnviado = "";   // forca o proximo `MandarCorpo`: um membro que volta nao pode esperar ruido
		Avisar(pl, $"seu {r.MembroDeVolta.Nome} volta a crescer.");
		GD.Print($"[server] {pl.Name} regenerou {r.MembroDeVolta.Nome} SOZINHO "
				 + $"(Regeneration {c.Corpo.Regen.Regeneration:0})");
	}

	/// <summary>
	/// ============================ A VOLTA DO OUTRO MUNDO -- o `ReviveMe()` do DM ============================
	/// `mob/proc/ReviveMe()` (`Death.dm:143-161`). Ele **desfaz tudo o que a morte fez**, e a lista e
	/// conferida item a item contra o `IrProAlem`:
	///
	///   | o que a morte fez                     | o que desfaz                                  |
	///   |---------------------------------------|-----------------------------------------------|
	///   | `dead = true`                         | `Reviver()`                                   |
	///   | a AUREOLA (`overlayList += 'Halo'`)   | e `dead`: apaga junto, sem uma segunda linha  |
	///   | levou o corpo pro alem                | `MandarProBerco`/`Correction` (o funil `DestinoDe`) |
	///   | deitou o corpo (a pose de cadaver)    | `Reviver()` limpa `dead` e `KO`               |
	///   | membros destrocados                   | `Corpo.Restaurar()` dentro do `Reviver`       |
	///   | o rabo, e com ele o ritmo de treino   | `AjustarGanhoDoRabo`                          |
	///   | tirou o preso da Sala do Tempo        | ja limpo no `IrProAlem` -- **nao volta**      |
	///   | o relogio da morte                    | zerado aqui                                   |
	///
	/// O QUE O DM FAZ E ESTE PORT AINDA NAO: `kaiTrainingAllowed = 0` (a licenca do Enma pra cruzar
	/// a barreira espiritual), `pk_karma_taken = 0` e `pk_rep_taken = 0`. Os tres campos **nao existem
	/// aqui** -- eles nascem com o Enma e com o karma por PK, que sao a etapa seguinte. Ficam listados
	/// pra a ausencia ser uma pendencia e nao um esquecimento. (O `hakai_mark = 0` do mesmo `ReviveMe`,
	/// `Death.dm:148`, mora na porta unica da volta a vida: `CombatState.Reviver`.)
	///
	/// **VIDA, MEMBROS, KI E FOLEGO INTEIROS** -- o `Revive()` do DM (`Death.dm:163-173`:
	/// `SpreadHeal(100,1,1)`, `RegrowLimb` em todo membro, `Ki = MaxKi`, `stamina = maxstamina`).
	/// A metade que este metodo entregava era o preco da volta GRATUITA por tempo, que morreu junto
	/// com o `MsNoAlem`: agora quem chama e o Enma (que cobra `Alem.PrecoDoReviveDoEnma` em zeni), as
	/// esferas e a tecnica de reviver, e o preco e deles. A morte, por sua vez, deixou de curar
	/// (ver `IrProAlem`) -- a cura mora AQUI, na volta.
	/// ====================================================================================================
	///
	/// ============================ ERA A TERRA CRAVADA, E ESSE E O BUG QUE NAO APARECE ============================
	/// Este metodo mandava todo mundo pra `SpawnZone` -- a Terra. Ligar o berco so no NASCIMENTO
	/// teria deixado o jogador nascendo em casa e ressuscitando na Terra, e ninguem perceberia por
	/// semanas: sao dois caminhos diferentes no codigo pra a mesma pergunta do jogador ("onde eu
	/// apareco?"). Por isso os dois saem do mesmo funil (`GameServer.Berco.cs`), que e o que o DM
	/// tinha num lugar so (`mob/proc/Locate()`).
	/// ========================================================================================================
	///
	/// O ENMA ENTROU (`GameServer.Alem.EnmaReviverPorZeni`): o revive por Zeni chama isto (sem o debuff
	/// de uma hora do DM desde 2026-10-23). A reencarnacao a 10% do BP e o Inferno por karma negativo
	/// continuam sendo a etapa seguinte.
	/// </summary>
	private void Renascer(ServerPlayer pl)
	{
		// MORRER DEVOLVE O CORPO INTEIRO, rabo incluso -- e o `Restaurar()` do Body. O ritmo
		// de treino precisa voltar junto, senao o Saiyajin ressuscitado ficaria com o bonus
		// de quem nao tem rabo e o rabo de volta no lugar.
		pl.Alma417.EnmaEm = 0;
		pl.Combate.Reviver(1, SegundosDeCarencia);
		AjustarGanhoDoRabo(pl);
		pl.Ficha.Ki = pl.Ficha.MaxKi;
		pl.Ficha.stamina = pl.Ficha.maxstamina;
		pl.RelogioDaMorte = 0;

		// ============================ A SALA DO TEMPO JA FOI DESTRANCADA, LA ATRAS ============================
		// **Decisao do dono, e nao um buraco**: depois de preso, *"so morrendo pra sair"*. A chamada de
		// `AMorteSaiDaSala` MORAVA AQUI, e estava certa enquanto morrer e renascer eram o mesmo
		// instante. Com a viagem no meio ela subiu pro `IrProAlem` (`GameServer.Alem.cs`), que e o
		// primeiro passo que de fato tira o corpo da sala -- deixa-la aqui manteria o morto marcado
		// como preso durante o minuto inteiro no Outro Mundo.
		//
		// NAO A REPONHA AQUI "por seguranca": ela seria a segunda copia, e a `SalaSessao` que ela
		// esquece (`EsquecerSessaoDaSala`) ja teria sido apagada uma vez.
		// ================================================================================================

		// `DestinoDe` e o funil de cima -- ele olha o DOMINIO escolhido como renascimento antes de
		// cair no berco. Ver `GameServer.Conquista.cs`.
		(ZoneKey destino, Vec2 onde) = Regresso417(pl) ?? DestinoDe(pl);

		// O DESTINO VAI JUNTO, e nao e economia: `DestinoDe` conta ao jogador quando o berco dele nao
		// existe mais (o REFUGIO, ver `GameServer.Refugio.cs`), e perguntar duas vezes na mesma morte
		// mandava a mesma frase duas vezes pro chat. Ver a sobrecarga do `MandarProBerco`.
		if (pl.Zone.Hash != destino.Hash) MandarProBerco(pl, (destino, onde));
		else
		{
			// MESMA ZONA: nao ha o que recarregar, so um teleporte dentro dela. O ponto vem do
			// funil do mesmo jeito -- num mundo gerado ele e a chegada que o gerador garantiu
			// livre, e num pre-feito e a celula livre mais perto do (249,250).
			pl.Pos = onde;
			var w = Protocol.Begin(Protocol.S2C.Correction);
			w.Put(pl.SeqInput);   // O PACOTE TEM DUAS PARTES desde o conserto do dash:
			// sequencia + posicao. Escrever so a posicao aqui mandava um pacote MALFORMADO --
			// o cliente leria a coordenada X como se fosse a sequencia.
			w.PutVec(pl.Pos);
			pl.Peer?.Send(w, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
		}

		GD.Print($"[server] {pl.Name} renasceu em {destino.Name} ({SegundosDeCarencia:0}s de carencia)");
	}
}
