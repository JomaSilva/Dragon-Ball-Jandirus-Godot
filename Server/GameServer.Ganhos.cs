using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Stats;

namespace Jandirus.Server;

/// <summary>
/// DE ONDE O PODER DA LUTA VEM -- o dono (2026-10-14): *"socar o ar ta dando bp, ganhar bp so seria socando seres (npcs)
/// ou players (e oq mais da, porem so ganha se o outro player atacar tb, precisa ter uma luta/troca de socos pra ganhar
/// poder de pvp, porem e o maior ganho do jogo) e objetos (e oq menos da) ou alvos de ki claro"*. Perguntado, ele fechou
/// o resto: objeto rende 0,1 do NPC; a troca rende 2x; ela vale se o outro te atacou nos ultimos 10 s (soco ou ki,
/// acertando, errando ou bloqueado); contra jogador so quem esta na troca ganha, e apanhar de NPC continua rendendo; e
/// o ki no nada nao rende -- so acertando alguem, um objeto ou os alvos do Ki Targets.
///
///   - SOCO: no ar, nada; num objeto, <see cref="GainKnobs.GanhoDeObjeto"/>; em alguem, o de sempre (gap, mestre)
///     vezes <see cref="FatorDaLuta"/> -- NPC 1 (antes da barra e do inimigo), jogador em troca <see cref="GainKnobs.GanhoDaTrocaPvp"/>, jogador
///     fora da troca 0; e por cima, a barra de quem ganha (o pedido 162) e o inimigo dele (2026-12-07, o pedido 308, abaixo). Vale pros dois
///     lados do golpe.
///   - KI: o ganho por acerto (`Acertar`) leva o mesmo fator; e o ganho que cada tecnica paga no gesto viaja com os
///     tiros dele e so sai quando um encosta em algo (abaixo).
///   - Os alvos do Ki Targets continuam pagando o `Train_Gain` deles no acerto (lote G12), intocados.
///
/// ============================ DIVERGENCIA DECLARADA DO DM ============================
/// No original o soco no ar treinava (`Attack_Gain()` sem alvo), cada verb de ki treinava NO DISPARO, acertando ou
/// nao, e jogador contra jogador rendia como qualquer luta. O que se ganhou: o poder sai de lutar, e nao de apertar
/// botao num canto do mapa (nem de surrar um amigo parado). O que se perdeu: sozinho e sem nada por perto ninguem
/// progride lutando -- sobram o verbo Train, a meditacao, os objetos e os alvos do Ki Targets.
/// =====================================================================================
///
/// ============================ O GANHO DO KI VIAJA COM O TIRO ============================
/// As tecnicas de ki pagam o `Blast_Gain` do DM no gesto: antes do tiro, depois, ou a cada tique do que esta
/// carregando. Elas continuam chamando no mesmo lugar, so que pelo <see cref="GanhoDeKi"/>, e o ganho vira um PACOTE
/// preso aos tiros daquele gesto: o primeiro que encostar em algo que conta o paga, com o peso do que encostou. Tiro
/// que morre no nada leva o pacote junto. A quantidade que um acerto rende e a de sempre; o que mudou e que errar
/// nao rende.
///
/// O GESTO E O QUADRO: ganho e tiro do mesmo jogador no mesmo quadro do motor caem no mesmo pacote, seja qual for a
/// ordem (a bola basica ganha antes de atirar, o Kit do Deus depois, a Barragem ganha uma vez e solta dez tiros). O
/// que carrega por varios tiques (o raio canalizado, a Death Ball, a Genkidama) diz de que tiro o ganho e. O pacote
/// que ja encostou paga na hora o que ainda chegar nele enquanto o encosto for recente (o raio que segue em cima do
/// alvo, o fim da Death Ball que acabou de bater).
///
/// O QUE NAO SOLTA TIRO paga em quem pegou: o Grilhao no alvo dele (<see cref="GanhoDeKiNoAlvo"/>); o sopro e o
/// rugido em quem foi marcado como agredido no mesmo quadro (o `MarcarAgressao` chama o <see cref="PagarOGestoSemTiro"/>).
/// Sem ninguem pego, nada.
/// ======================================================================================
///
/// ============================ LUTAR DE VERDADE RENDE MAIS QUE O SPAR RELAXADO (dono, 2026-10-28, o pedido 148) ============================
/// *"Atualmente o meta de treinar é ficar relaxed e mirar nos braços pro spar durar mais e desligar knock back, vamos fazer com q lutar com
/// 100% de poder, kock back ligado etc, deem mais bp em um treino do q um relaxed se socando"*. Duas pecas, so entre jogadores numa troca:
///   - O GOLPE: o ganho de cada golpe da troca leva a barra de QUEM GANHA (`PoderEmUso.FatorDaTroca`, pelo <see cref="FatorDaLuta"/>): 1x
///     com o poder inteiro, uma reta ate <see cref="GainKnobs.TrocaNoPiso"/> a 1% -- e relaxado e o piso. Cada lado do golpe com a sua barra.
///   - A RESERVA (o *"bp invisivel"*): a 5 Hz, enquanto a troca vive e a luta esta quente (golpe entre jogadores nos ultimos
///     <see cref="GainKnobs.SegundosDeLutaQuente"/> s), cada um guarda `PoderEmUso.ReservaPorSegundo` -- pela barra, e nada relaxado ou com o
///     knockback desligado. A troca seguinte a paga; sem troca na janela, ela se perde (<see cref="CuidarDaReservaDaLuta"/>).
/// O dono perguntou se havia jeito melhor sem a reserva. O que pensei foi pagar no golpe o tempo desde a troca anterior, sem guardar nada --
/// e isso deixaria relaxar entre as trocas e ficar pronto so no instante do soco (ficar pronto e na hora). A reserva enche tique a tique,
/// com a barra de cada tique, e fecha essa porta.
/// ==========================================================================================================================================
///
/// ============================ A RESERVA TAMBEM NA LUTA CONTRA NPC, MAIS DEVAGAR (dono, 2026-12-06, o pedido 296) ============================
/// *"e faça o pve tb ter aquilo do pvp q um bp invisivel vai acumulando e libera no soco, so q ele sobe mais devagar etc ja q pve é pra dar
/// menos poder q o pvp"*. A mesma maquina da reserva de cima, com relogios proprios (<see cref="CuidarDaReservaDoPve"/>):
///   - A TROCA COM UM NPC e o golpe do JOGADOR que chega num NPC que o atacou na janela (<see cref="GainKnobs.SegundosDaTroca"/>). E esse
///     golpe que paga a reserva -- o *"libera no soco"* -- e e ele que a deixa encher: ela enche a 5 Hz nos
///     <see cref="GainKnobs.SegundosDeLutaQuente"/> s seguintes a ele, a <see cref="GainKnobs.ReservaNoPve"/> da do PvP (pela barra, e nada
///     relaxado ou com o knockback desligado, igual).
///   - SO O GOLPE DO JOGADOR CONTA, e nao o que ele leva. Entre dois jogadores a luta fica quente com o golpe de qualquer um dos dois; o NPC
///     bate sozinho e pra sempre, e quem ficasse parado apanhando encheria a reserva de graca. O golpe levado rende o dele, como sempre.
///   - O NPC QUE NAO REVIDA NAO ABRE TROCA (o corpo parado, o caido, o proprio companheiro), E O BICHO TAMBEM NAO: contra bicho nao ha bonus
///     de luta (`Animais.SemBonusDeLuta`, `GolpeDeBichoNaoTreina`), e a reserva e um.
///   - NO TIQUE EM QUE A DO PvP ENCHE, ESTA NAO ENCHE: quem luta com um jogador e um NPC ao mesmo tempo guarda uma reserva so, a maior.
///   - SEM TROCA NA JANELA ela se perde, igual.
/// Escolhas minhas, a confirmar: a metade; so o golpe do jogador; o bicho de fora; e a aula do Whis e do Bills fica como esta (ja rende
/// `BillsEWhis.GanhoDoTreino` por golpe: o `FatorDaLuta` sai por ela antes de marcar a troca).
/// ==========================================================================================================================================
///
/// ======================== O INIMIGO MUITO MAIS FRACO RENDE MENOS, E O LETAL RENDE MAIS (dono, 2026-12-07, o pedido 308) ========================
/// *"quando um player luta em 100% eles ganham o maximo de poder, ate ai beleza, mas isso acontece ate quando eles sao mt mais fortes q o outro
/// player"* -- e *"seria bom ter um estagio acima, ao qual caso o inimigo estaja no modo lethal de combate ... os ganhos devem aumentar bastante"*.
///   - O FRACO: o ganho de quem ganha leva `PoderEmUso.FatorDoInimigoFraco` -- 1x com o inimigo expressando 90% do poder dele ou mais, uma reta
///     ate 10% com o inimigo a 10% ou menos. Acima de 100% sobe o gap (`Fighter.FightGainMult`, ate 2x) -- desde o pedido 309 (2026-12-07),
///     so pra quem luta com o poder inteiro (`PoderEmUso.ComOPoderInteiro`: de pe, sem sumir e com a barra em 90% ou mais), e sobre o 100% dele.
///     O dono: *"2x bonus seria somente quando o inimigo e mais forte q o seu 100% e vc esta em 100%"* -- e *"Deixa ate 90% contar so por precaucao"*.
///   - O LETAL: o inimigo com o `CombatState.Letal` ligado rende <see cref="GainKnobs.GanhoContraInimigoLetal"/> vezes; o de quem ganha nao
///     conta. Os dois se multiplicam (<see cref="FatorDoInimigo"/>).
///   - (2026-12-08, o pedido 322) O MORTO NAO LEVA O DOBRO DO LETAL: quem ganha com o `Ficha.dead` fica sem ele, contra jogador e contra NPC
///     (o fraco continua). O dono: *"o bonus de lutar contra alguem no lethal deve ser desativado caso o personagem esteja morto, pq 
///     tao abusando disso e virou meio q um meta"*. E o morto que GANHA: o vivo que luta contra um morto no letal continua com o dobro.
///   - ONDE: no <see cref="FatorDaLuta"/>, contra o OUTRO corpo do golpe -- o golpe dado, o levado, o acerto de ki e o pacote de ki --, e so
///     quando quem ganha e jogador (o NPC continua com 1). O bicho conta como qualquer NPC. A aula do Whis e do Bills e o mesmo IP saem antes.
///   - AS RESERVAS: onde a troca e marcada fica gravado o fator do inimigo de cada jogador (`ServerPlayer.FatorDoInimigoNoPvp`, `...NoPve`), e o
///     ENCHER de cada reserva o leva; o pagamento fica como esta.
/// A razao e o poder EXPRESSO dos dois, a barra incluida (o dono confirmou em 2026-12-07: *"Poder em uso"*). Quem baixa a barra ate o poder
/// do fraco fica so com a perda da barra (ate 1/4, o pedido 162). Escolhas minhas, a confirmar: o dobro do letal e o piso da reta em 10% do poder.
/// ==============================================================================================================================================
/// </summary>
public partial class GameServer
{
	// ---------------------------------------------------------------- a troca de golpes

	/// <summary>Quem atacou quem, e quando: (agressor, vitima) -> ms. E a memoria da troca.</summary>
	private readonly Dictionary<(int Agressor, int Vitima), long> _ultimoAtaque = [];

	private static long JanelaDaTrocaMs => (long)(GainKnobs.SegundosDaTroca * 1000);

	/// <summary>
	/// FULANO ATACOU SICRANO: soco que saiu contra ele (acertando, aparado ou esquivado), ki que encostou nele, ou ki
	/// atirado com ele marcado. Chamado pelo `MarcarAgressao` (o soco, a explosao e o impacto do tiro de ki), pelo `Disparar`, pelo
	/// `GanhoDeKiNoAlvo` (o Grilhao) e pelo `Acertar` (o impacto do tiro de arma). (2026-12-10, o pedido 379) O `Acertar` o chamava por
	/// fora do funil pra todo tiro; hoje e o funil que o chama, no passo 1 do impacto -- (2026-12-11, o pedido 380) menos o do tiro de
	/// ARMA, que ficou como era.
	/// </summary>
	private void RegistrarAtaque(ServerPlayer agressor, ServerPlayer vitima)
	{
		if (agressor.Id == vitima.Id) return;
		long agora = NowMs();
		_ultimoAtaque[(agressor.Id, vitima.Id)] = agora;
		if (agressor.AlvoRival417 != 0 && agressor.AlvoRival417 != vitima.Id) LimparExtra417(agressor);
		TrocaLiga412(agressor, vitima);
		// (2026-10-28, o pedido 148) GOLPE ENTRE JOGADORES ESQUENTA A LUTA dos dois -- e so com ela quente a reserva enche
		if (EhJogador(agressor) && EhJogador(vitima)) agressor.GolpeNaTrocaEm = vitima.GolpeNaTrocaEm = agora;
		// So a janela importa: o que passou dela nao responde mais nada, e sai daqui pra a memoria nao crescer com toda
		// briga que o servidor ja viu.
		if (_ultimoAtaque.Count > 512)
			foreach (var velho in _ultimoAtaque.Where(kv => agora - kv.Value > JanelaDaTrocaMs).Select(kv => kv.Key).ToList())
				_ultimoAtaque.Remove(velho);
	}

	private bool AtacouHaPouco(ServerPlayer agressor, ServerPlayer vitima) =>
		_ultimoAtaque.TryGetValue((agressor.Id, vitima.Id), out long quando) && NowMs() - quando <= JanelaDaTrocaMs;

	/// <summary>
	/// QUANTO UM GOLPE ENTRE ESTES DOIS RENDE, em vezes do ganho contra um NPC, por cima do gap e do mestre -- pros dois
	/// lados do golpe. Com um NPC no meio: a barra de quem ganha, se for jogador (2026-10-29, o pedido 162; era 1). Entre dois jogadores: a troca
	/// se o ALVO atacou o ATACANTE na janela, e zero se nao. E o *"precisa ter uma luta"*: bater em quem nao revida nao
	/// rende, e apanhar sem revidar tambem nao.
	///
	/// (2026-10-28, o pedido 148) NA TROCA, O GANHO LEVA A BARRA DE QUEM GANHA (`PoderEmUso.FatorDaTroca`): o atacante, ou o alvo quando
	/// <paramref name="quemGanha"/> diz que o ganho e dele (quem apanha). E a troca fica marcada nos dois, pra a reserva da luta se pagar.
	///
	/// (2026-12-07, o pedido 308) E NOS DOIS CASOS, QUANDO QUEM GANHA E JOGADOR, O INIMIGO DELE CONTA (<see cref="FatorDoInimigo"/>): o OUTRO
	/// corpo do golpe, muito mais fraco, rende menos, e no letal rende <see cref="GainKnobs.GanhoContraInimigoLetal"/> vezes. Onde a troca e
	/// marcada fica gravado o fator do inimigo de cada jogador, que as reservas da luta levam no encher. A aula do Whis e do Bills e o mesmo IP
	/// saem antes e nao mudam.
	/// </summary>
	private double FatorDaLuta(ServerPlayer atacante, ServerPlayer alvo, ServerPlayer? quemGanha = null)
	{
		// (2026-10-24) O TREINO COM O WHIS E O BILLS RENDE MUITO (o dono: *"igual no anime"*) -- os dois lados de todo golpe, enquanto a aula
		// durar. Ver `BillsEWhis.GanhoDoTreino`.
		if (!Jandirus.Core.Npc.BillsEWhis.TreinoRendeOComumDeTeste && TreinoDivinoEntre(atacante, alvo)) return Jandirus.Core.Npc.BillsEWhis.GanhoDoTreino;
		// (2026-10-27) DO MESMO IP NAO RENDE NADA (o pedido 110): dois personagens da mesma conexao nao treinam um no outro -- os dois lados do
		// golpe, soco, ki e tecnica. Ver `GameServer.MesmoIp.cs`.
		if (MesmoIp(atacante, alvo)) return 0;
		ServerPlayer ganha = quemGanha ?? atacante;
		// (2026-10-29, o pedido 162) COM UM NPC NO MEIO A BARRA TAMBEM CONTA -- o dono: *"lembrando q abaixar o poder faz o seus ganhos de treino
		// cairem linearmente, se o bp do inimigo for menor ou igual a 1% do seu bp, vc vai ganhar apenas 1/4 dos ganhos"*. A mesma reta da troca
		// (`PoderEmUso.FatorDaTroca`), pela barra de quem ganha quando ele e jogador; o NPC que ganha continua com 1.
		if (!EhJogador(atacante) || !EhJogador(alvo))
		{
			// (2026-12-06, o pedido 296) A TROCA COM UM NPC FICA MARCADA NO JOGADOR QUE BATEU, pra a reserva do PvE encher e se pagar: o golpe e
			// DELE, e o NPC -- que nao e bicho -- o atacou na janela (`AtacouHaPouco`, o mesmo "precisa ter uma luta" de baixo).
			if (EhJogador(atacante) && !EhAnimal(alvo) && AtacouHaPouco(alvo, atacante))
			{
				atacante.TrocouComNpcEm = NowMs();
				// (2026-12-10, o pedido 364) A TROCA COM O NPC TAMBEM COMECA A LUTA DO AQUECIDO: a barra cheia do self train se gasta aqui e
				// arma os 5 minutos (`AquecimentoDoTreino.Armar`) -- antes do fator de baixo, entao este golpe ja rende os 25%
				AquecimentoDoTreino.Armar(atacante.Ficha, atacante.TrocouComNpcEm);
				// (2026-12-07, o pedido 308) ...e o fator deste NPC (o fraco, o letal), que a reserva do PvE leva no encher
				atacante.FatorDoInimigoNoPve = FatorDoInimigo(atacante, alvo);
			}
			// (2026-12-10, o pedido 364) ...vezes o aquecido de quem ganha (`AquecimentoDoTreino.Fator`: 1,25x nos 5 minutos que a troca armou)
			double aquecidoNoNpc = AquecimentoDoTreino.Fator(ganha.Ficha, NowMs());
			// (2026-12-07, o pedido 308) ...e o inimigo de quem ganha, quando ele e jogador -- o bicho conta igual
			return EhJogador(ganha) ? PoderEmUso.FatorDaTroca(ganha.Ficha) * FatorDoInimigo(ganha, InimigoDe(ganha, atacante, alvo)) * aquecidoNoNpc : 1;
		}
		if (GainKnobs.PvpSemTrocaDeTeste) return 1;
		if (!AtacouHaPouco(alvo, atacante)) return 0;
		atacante.TrocouEm = alvo.TrocouEm = NowMs();
		// (2026-12-10, o pedido 364) A TROCA ENTRE JOGADORES COMECA A LUTA DO AQUECIDO PROS DOIS: quem tem a barra cheia arma os 5 minutos
		// aqui (`AquecimentoDoTreino.Armar`), antes do fator de baixo -- este golpe ja rende os 25%
		AquecimentoDoTreino.Armar(atacante.Ficha, atacante.TrocouEm);
		AquecimentoDoTreino.Armar(alvo.Ficha, alvo.TrocouEm);
		// (2026-12-07, o pedido 308) CADA UM GRAVA O FATOR DO SEU INIMIGO (o outro), pra a reserva do PvP -- seja quem for o `quemGanha` desta
		// chamada: o golpe passa por aqui duas vezes, por quem bate e por quem apanha, e as duas gravam o mesmo
		atacante.FatorDoInimigoNoPvp = FatorDoInimigo(atacante, alvo);
		alvo.FatorDoInimigoNoPvp = FatorDoInimigo(alvo, atacante);
		// (2026-12-10, o pedido 364) ...vezes o aquecido de quem ganha (`AquecimentoDoTreino.Fator`)
		double aquecidoNaTroca = AquecimentoDoTreino.Fator(ganha.Ficha, NowMs());
		return GainKnobs.GanhoDaTrocaPvp * PoderEmUso.FatorDaTroca(ganha.Ficha)
			* FatorDoInimigo(ganha, InimigoDe(ganha, atacante, alvo)) * aquecidoNaTroca * FatorRival417(atacante, alvo);
	}

	/// <summary>
	/// (2026-12-07, o pedido 308) O QUE O INIMIGO FAZ COM O GANHO DE QUEM GANHA: o muito mais fraco rende menos (`PoderEmUso.FatorDoInimigoFraco`,
	/// pelo poder expresso dos dois) e o que esta no LETAL rende <see cref="GainKnobs.GanhoContraInimigoLetal"/> vezes -- so o letal do inimigo
	/// conta, e o de quem ganha nao. Os dois se multiplicam. Lido pelo <see cref="FatorDaLuta"/>, que tambem o grava pras reservas da luta.
	/// </summary>
	private static double FatorDoInimigo(ServerPlayer quemGanha, ServerPlayer inimigo)
	{
		if (GainKnobs.InimigoNaoContaDeTeste) return 1;   // o jogo de antes do pedido 308 (bancada)
		// (2026-12-08, o pedido 322) O MORTO QUE GANHA NAO LEVA O DOBRO DO LETAL -- ver o cabecalho. O fraco continua contando.
		bool letal = inimigo.Combate?.Letal == true && !quemGanha.Ficha.dead;
		return PoderEmUso.FatorDoInimigoFraco(quemGanha.Ficha, inimigo.Ficha) * (letal ? GainKnobs.GanhoContraInimigoLetal : 1);
	}

	/// <summary>(2026-12-07, o pedido 308) O INIMIGO DE QUEM GANHA NUM GOLPE: o outro corpo dele -- o alvo pra quem bate, o atacante pra quem apanha.</summary>
	private static ServerPlayer InimigoDe(ServerPlayer quemGanha, ServerPlayer atacante, ServerPlayer alvo) =>
		ReferenceEquals(quemGanha, alvo) ? atacante : alvo;

	/// <summary>
	/// (2026-10-28, o pedido 148) A RESERVA DA LUTA, no laco das fichas (5 Hz): enquanto a troca vive (<see cref="GainKnobs.SegundosDaTroca"/>)
	/// e a luta esta quente, ela enche pela barra e pelo knockback (`PoderEmUso.ReservaPorSegundo`) e -- 2026-12-07, o pedido 308 -- pelo fator do
	/// inimigo da ultima troca (`ServerPlayer.FatorDoInimigoNoPvp`, gravado pelo <see cref="FatorDaLuta"/>); a troca seguinte a paga pelo funil do
	/// soco (`AttackGain`: a gravidade do lugar, o banco do potencial, o peso); fora da troca, o que sobrou se perde.
	/// </summary>
	private void CuidarDaReservaDaLuta(ServerPlayer pl)
	{
		if (!EhJogador(pl)) return;
		long agora = NowMs();
		CuidarDaReservaDoPve(pl, agora);   // (2026-12-06, o pedido 296) a da luta contra NPC -- antes do `return` da janela desta
		if (agora - pl.TrocouEm > JanelaDaTrocaMs)
		{
			pl.ReservaDaLuta = 0;   // *"se passar mt tempo e acabarem saindo do combate, esse bp invisivel por tick é descartado"*
			LimparExtra417(pl);
			return;
		}
		// (2026-12-10, o pedido 364) ...e o aquecido de quem enche (`AquecimentoDoTreino.Fator`): armado, a reserva enche 1,25x
		double aquecidoNaReserva = AquecimentoDoTreino.Fator(pl.Ficha, agora);
		// (2026-12-07, o pedido 308) ...vezes o fator do inimigo da ultima troca: o muito mais fraco enche menos, o letal o dobro
		bool rival = ReservaComRival417(pl, agora);
		if (!rival) LimparExtra417(pl);
		if (agora - pl.GolpeNaTrocaEm <= (long)(GainKnobs.SegundosDeLutaQuente * 1000))
		{
			double parcela = PoderEmUso.ReservaPorSegundo(pl.Ficha, pl.Knockback) * SegundosPorFicha * pl.FatorDoInimigoNoPvp * aquecidoNaReserva;
			pl.ReservaDaLuta += parcela;
			if (rival) pl.ReservaRival417 += parcela * ExtraDoPar417;
		}
		if (pl.TrocouEm > pl.ReservaPagaEm && pl.ReservaDaLuta > 0)
		{
			pl.Ficha.AttackGain(_rng, pl.ReservaDaLuta + pl.ReservaRival417, soOBp: true);
			pl.ReservaRival417 = 0;
			pl.ReservaDaLuta = 0;
			pl.ReservaPagaEm = agora;
		}
	}

	/// <summary>
	/// (2026-12-06, o pedido 296) A RESERVA DA LUTA CONTRA NPC -- a mesma maquina da de cima, com os relogios do PvE (`TrocouComNpcEm`,
	/// `ReservaDoPvePagaEm`): enche nos <see cref="GainKnobs.SegundosDeLutaQuente"/> s seguintes ao golpe do jogador num NPC que o atacou, a
	/// <see cref="GainKnobs.ReservaNoPve"/> da do PvP (a barra e o knockback contam igual, e -- 2026-12-07, o pedido 308 -- o fator do NPC da
	/// ultima troca, `ServerPlayer.FatorDoInimigoNoPve`); o golpe seguinte dele num NPC que revidou a paga
	/// pelo mesmo funil (`AttackGain`, so o BP); fora da janela, o que sobrou se perde. E no tique em que a do PvP enche, esta nao enche.
	/// Chamada pelo <see cref="CuidarDaReservaDaLuta"/>, que ja deixou passar so jogador.
	/// </summary>
	private void CuidarDaReservaDoPve(ServerPlayer pl, long agora)
	{
		long desdeOGolpe = agora - pl.TrocouComNpcEm;
		if (GainKnobs.PveSemReservaDeTeste || desdeOGolpe > JanelaDaTrocaMs)
		{
			pl.ReservaDoPve = 0;   // fora da janela (ou no jogo de antes, pelo botao), o que sobrou se perde
			return;
		}
		long quente = (long)(GainKnobs.SegundosDeLutaQuente * 1000);
		bool aDoPvpEnche = agora - pl.TrocouEm <= JanelaDaTrocaMs && agora - pl.GolpeNaTrocaEm <= quente;
		// (2026-12-10, o pedido 364) ...e o aquecido de quem enche, como a do PvP
		double aquecidoNaReservaDoPve = AquecimentoDoTreino.Fator(pl.Ficha, agora);
		// (2026-12-07, o pedido 308) ...vezes o fator do NPC da ultima troca, como a do PvP
		if (desdeOGolpe <= quente && !aDoPvpEnche)
			pl.ReservaDoPve += PoderEmUso.ReservaPorSegundo(pl.Ficha, pl.Knockback) * SegundosPorFicha * pl.FatorDoInimigoNoPve * aquecidoNaReservaDoPve
							   * (GainKnobs.ReservaDoPveNoRitmoDoPvpDeTeste ? 1 : GainKnobs.ReservaNoPve);
		if (pl.TrocouComNpcEm > pl.ReservaDoPvePagaEm && pl.ReservaDoPve > 0)
		{
			pl.Ficha.AttackGain(_rng, pl.ReservaDoPve, soOBp: true);   // o *"libera no soco"*
			pl.ReservaDoPve = 0;   // paga: a proxima recomeca do zero
			pl.ReservaDoPvePagaEm = agora;
		}
	}

	// ---------------------------------------------------------------- o ganho do ki

	/// <summary>
	/// O GANHO DE KI DE UM GESTO, preso aos tiros que ele soltou. Pago pelo primeiro encosto que conta; dali em diante o
	/// que ainda chegar nele paga na hora, enquanto o encosto for recente.
	/// </summary>
	private sealed class PacoteDeKi
	{
		/// <summary>Cada ganho que o gesto pagaria: o multiplicador, e se e de punho (`Attack_Gain`) em vez de `Blast_Gain`.</summary>
		public readonly List<(double Mult, bool DePunho)> Ganhos = [];
		public ulong Quadro;
		public long Nasceu;
		public int Tiros;
		/// <summary>O peso do encosto que pagou o pacote; zero enquanto nada que conta foi tocado.</summary>
		public double Fator;
		public long EncostouEm;
		public int ParDeKi417;
	}

	private readonly Dictionary<int, PacoteDeKi> _gestoDeKi = [];          // jogador -> o pacote do quadro de agora
	private readonly Dictionary<Projetil, PacoteDeKi> _pacoteDoTiro = [];  // tiro -> o pacote que ele carrega

	/// <summary>Quanto tempo um encosto continua "em cima" pra pagar o que ainda chega no pacote dele.</summary>
	private const long EncostoRecenteMs = 1500;

	/// <summary>
	/// O `Blast_Gain` (ou o `Attack_Gain`, com <paramref name="dePunho"/>) que uma tecnica de ki paga no gesto, `vezes`
	/// vezes. Vai pro pacote dos tiros deste quadro -- ou pro do <paramref name="tiro"/>, no que carrega por tiques.
	/// </summary>
	private void GanhoDeKi(ServerPlayer pl, int vezes = 1, double mult = 1, Projetil? tiro = null, bool dePunho = false)
	{
		if (GainKnobs.KiRendeNoDisparoDeTeste)
		{
			for (int i = 0; i < vezes; i++) PagarUm(pl, mult, dePunho);
			return;
		}
		PacoteDeKi pacote = tiro != null ? PacoteDoTiro(tiro) : PacoteDoGesto(pl);
		for (int i = 0; i < vezes; i++) pacote.Ganhos.Add((mult, dePunho));
		if (pacote.Fator > 0 && NowMs() - pacote.EncostouEm <= EncostoRecenteMs) Pagar(pacote, pl);
	}

	/// <summary>O GESTO DE KI QUE PEGA O ALVO DIRETO (o Grilhao): conta como ataque nele e paga na hora, com o peso da luta.</summary>
	private void GanhoDeKiNoAlvo(ServerPlayer pl, ServerPlayer alvo, int vezes)
	{
		RegistrarAtaque(pl, alvo);
		double fator = GainKnobs.KiRendeNoDisparoDeTeste ? 1 : FatorDaLuta(pl, alvo);
		if (fator <= 0) return;
		for (int i = 0; i < vezes; i++) PagarUm(pl, fator, dePunho: false);
	}

	/// <summary>
	/// O TIRO QUE ACABOU DE NASCER leva o pacote do gesto. Chamado pelo `Disparar` -- e atirar com alguem marcado e atacar
	/// essa pessoa, acerte ou nao: conta pra troca. (A bola ainda em formacao e o alvo de treino, `Inerte`, nao atacam.)
	/// </summary>
	private void PrenderOGanhoNoTiro(ServerPlayer pl, Projetil p)
	{
		PacoteDeKi pacote = PacoteDoGesto(pl);
		pacote.Tiros++;
		_pacoteDoTiro[p] = pacote;
		if (!p.Inerte && Marcado(pl) is { } mira) RegistrarAtaque(pl, mira);

		// O pacote de um tiro morto so serve no instante em que ele morre (o fim da Death Ball chega logo depois do
		// impacto); um minuto depois ja nao paga nada, e sai daqui. Meia hora depois sai de qualquer jeito: nenhum tiro
		// vive tanto, e o que sumiu de uma lista sem passar pelo `Matar` continuaria "vivo" aqui pra sempre.
		if (_pacoteDoTiro.Count > 256)
		{
			long agora = NowMs();
			foreach (Projetil velho in _pacoteDoTiro
						 .Where(kv => agora - kv.Value.Nasceu > (kv.Key.Vivo ? 1_800_000 : 60_000)).Select(kv => kv.Key).ToList())
				_pacoteDoTiro.Remove(velho);
		}
	}

	/// <summary>
	/// UM TIRO ENCOSTOU EM ALGO que rende `fator`: um corpo (<see cref="FatorDaLuta"/>), uma parede ou o chao de um
	/// planeta (<see cref="GainKnobs.GanhoDeObjeto"/>). Paga o pacote dele. O jogador fora da troca (fator 0) nao paga
	/// nem gasta o pacote: ele espera outro tiro do gesto encostar em algo que conte.
	/// </summary>
	private void AoTiroEncostar(Projetil p, ServerPlayer? dono, double fator, ServerPlayer? alvo = null)
	{
		if (dono == null || !_pacoteDoTiro.TryGetValue(p, out PacoteDeKi? pacote)) return;
		// O PRIMEIRO ENCOSTO DA O PESO, e o pacote sai uma vez so: os outros tiros do gesto (a Barragem que acerta dez
		// vezes) ja pagam o acerto deles no `Acertar`, e nao pagam o gesto de novo.
		ContatoDeKi417(pacote, dono, alvo, fator);
		if (fator <= 0) return;
		pacote.EncostouEm = NowMs();
		Pagar(pacote, dono);
	}

	/// <summary>
	/// O GESTO DE KI SEM TIRO PEGOU ALGUEM (o sopro, o rugido): o pacote dele -- deste quadro, sem tiro nenhum -- paga com
	/// o peso de quem foi pego. Chamado pelo `MarcarAgressao`.
	/// </summary>
	private void PagarOGestoSemTiro(ServerPlayer agressor, ServerPlayer vitima)
	{
		if (!_gestoDeKi.TryGetValue(agressor.Id, out PacoteDeKi? pacote) || pacote.Tiros > 0
			|| pacote.Quadro != Engine.GetProcessFrames() || pacote.Ganhos.Count == 0)
			return;
		double fator = FatorDaLuta(agressor, vitima);
		ContatoDeKi417(pacote, agressor, vitima, fator);
		if (fator <= 0) return;
		pacote.EncostouEm = NowMs();
		Pagar(pacote, agressor);
	}

	/// <summary>O pacote do gesto de agora: o mesmo pra todo ganho e todo tiro deste jogador neste quadro do motor.</summary>
	private PacoteDeKi PacoteDoGesto(ServerPlayer pl)
	{
		ulong quadro = Engine.GetProcessFrames();
		if (_gestoDeKi.TryGetValue(pl.Id, out PacoteDeKi? deste) && deste.Quadro == quadro) return deste;
		var novo = new PacoteDeKi { Quadro = quadro, Nasceu = NowMs() };
		// (o de um quadro que passou nao serve pra mais nada aqui: os tiros que o levam ja o tem)
		if (_gestoDeKi.Count > 256)
			foreach (int velho in _gestoDeKi.Where(kv => kv.Value.Quadro != quadro).Select(kv => kv.Key).ToList())
				_gestoDeKi.Remove(velho);
		_gestoDeKi[pl.Id] = novo;
		return novo;
	}

	/// <summary>O pacote que o tiro carrega; o tiro que nasceu sem passar pelo `Disparar` ganha um agora.</summary>
	private PacoteDeKi PacoteDoTiro(Projetil tiro)
	{
		if (!_pacoteDoTiro.TryGetValue(tiro, out PacoteDeKi? pacote))
			_pacoteDoTiro[tiro] = pacote = new PacoteDeKi { Quadro = Engine.GetProcessFrames(), Nasceu = NowMs(), Tiros = 1 };
		return pacote;
	}

	private void Pagar(PacoteDeKi pacote, ServerPlayer dono)
	{
		double fator = FatorDoKi417(pacote, dono);
		foreach ((double mult, bool dePunho) in pacote.Ganhos) PagarUm(dono, mult * fator, dePunho);
		pacote.Ganhos.Clear();
	}

	private void PagarUm(ServerPlayer pl, double mult, bool dePunho)
	{
		if (dePunho) pl.Ficha.AttackGain(_rng, mult);
		else pl.Ficha.BlastGain(_rng, mult);
	}

	// ---------------------------------------------------------------- o corte da saga (2026-12-06, o pedido 300)

	/// <summary>
	/// (`--ganhoteste`, familia 11) O CORTE DA SAGA VALE NESTE PROCESSO DE BANCADA -- a familia dele o pede. Fora dela, num processo de bancada
	/// o corte nasce desligado (<see cref="CorteDaSagaValeNesteProcesso"/>): as bancadas que ja existiam medem o ganho inteiro, e o `sagas.json`
	/// do desenvolvedor nao decide o que elas medem. Falso fora da familia; o jogo de verdade nao le isto.
	/// </summary>
	internal static bool CorteDaSagaNaBancadaDeTeste;

	/// <summary>
	/// O CORTE DA SAGA VALE AQUI? No jogo de verdade (o servidor da VPS, o DBJ.exe, o "Hospedar partida"), sempre; num processo de bancada ou de
	/// robo (`ProcessoDeBancada`), so com o botao da familia que o mede. Separado pra a bancada conferir as duas pontas.
	/// </summary>
	internal static bool CorteDaSagaValeNesteProcesso(bool processoDeBancada) => !processoDeBancada || CorteDaSagaNaBancadaDeTeste;

	/// <summary>
	/// (2026-12-06, o pedido 300) O CORTE DOS GANHOS DE PODER SEGUE A SAGA DO SERVIDOR -- o dono: *"no inicio pre saga freeza todos vao ter o
	/// corte q comentei, apos derrotar vegeta na terra, os ganhos voltam ao normal sem corte"*. O UNICO escritor do `CorteDaSaga.Ligado` (a
	/// porcentagem e do admin, e nao passa por aqui): ligado enquanto a saga nao passou da derrota do Vegeta na Terra (`Sagas.PassouDoVegeta`).
	/// Chamado onde o estado das sagas muda: a carga (`CarregarSagas`), toda gravacao (`SalvarSagas` -- a queda do chefe, a vitoria do elo, os
	/// comandos de admin; por isso o corte sai NO MESMO TIQUE em que o Vegeta cai), a limpeza total (`ZerarSagas`) e o topo do tique das sagas
	/// (`TickDasSagas`, pra quem troca o estado sem gravar: as bancadas e os palcos de robo).
	/// </summary>
	private void AtualizarOCorteDaSaga()
	{
		// (2026-12-16, o pedido 407) As duas fases mudam no mesmo tique, inclusive ao carregar ou reiniciar a saga.
		bool vale = CorteDaSagaValeNesteProcesso(ProcessoDeBancada.Value);
		bool passou = Jandirus.Core.Npc.Sagas.PassouDoVegeta(_cadeia, _sagas);
		CorteDaSaga.Ligado = vale && !passou;
		CorteDaSaga.DepoisDeVegeta = vale && passou;
	}

	// (2026-12-16, o pedido 407) A propria janela da reserva cobre o folego entre golpes. Nunca contar dois corpos na mesma fusao.
	private void ContarOPasseDeTreino(ServerPlayer pl)
	{
		if (!EhJogador(pl) || pl.PossuidoPor != 0 || FusaoDe(pl.Id)?.Passageiro == pl) return;
		long agora = NowMs();
		// (2026-12-16, o pedido 412) O evento muda o peso do mesmo passe da troca, sem somar outro relogio.
		PasseDeAtividade412(pl, agora);
	}
}
