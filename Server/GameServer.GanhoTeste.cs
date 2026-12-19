using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// A BANCADA DE ONDE O PODER DA LUTA VEM (`--ganhoteste`) -- as regras do dono (2026-10-14) que moram no
/// `GameServer.Ganhos.cs`. Dois clientes crus entram pela porta e viram JOGADORES de verdade (a troca de golpes so
/// existe entre jogadores); o NPC e um corpo forjado. Tudo pelo caminho de producao: o soco e o `Atacar`, o tiro e o
/// `BasicBlast`, e o voo dele e o `TickDosProjeteis`.
///
///   1. O SOCO: no ar nao rende; numa parede de verdade do mapa rende 0,1 do soco num NPC.
///   2. JOGADOR CONTRA JOGADOR: sem troca nao rende, pra quem bate nem pra quem apanha; com troca rende 2x o do NPC,
///      pros dois lados; a troca passa depois de 10 s; e apanhar de NPC continua rendendo.
///   3. O KI: no vento nao rende (nem no disparo, nem depois); acertando um NPC rende e paga o pacote do gesto; numa
///      parede paga o peso de objeto; num jogador fora da troca nao rende; e o tiro atirado num jogador marcado,
///      mesmo errando, abre a troca pra ele.
///   4. OS CONTRA-EXEMPLOS: `SocoNoArRendeDeTeste`, `KiRendeNoDisparoDeTeste` e `PvpSemTrocaDeTeste` poem cada regra
///      antiga de volta, e a prova de cada uma sabe reprovar.
///   6. (2026-10-16) O LUGAR MULTIPLICA O TIQUE: um minuto de `Treinar` de producao em 1x, 10x e 100x, com peso, meditando e
///      no espaco, e o soco de producao em 10x -- o BP medido segue o numero do painel (1x sem nada); a aclimatacao NAO mexe no
///      ganho (e PODER: o `gravFelt`, que o pacote da aba de Formas leva). Contra-exemplo: `GainKnobs.GravidadeNaoMultiplicaDeTeste`.
///   7. (2026-10-26) O BANCO DO POTENCIAL, COMO NO DU (o pedido 95): o potencial guardado nao pinga mais no BP -- no treino em 1x e a
///      500x com o peso no teto, meditando e no soco, o mesmo minuto com dez vezes o BP de potencial rende o mesmo que sem --, e cada
///      ganho guarda de 20 a 40% de si no banco (30 a 60% no Prodigial). O caso do relato de 2026-10-20 (uma hora a 500x, de 1B com
///      14B de potencial) sobe so o esforco. Contra-exemplo: `Fighter.PotencialSemBancoDeTeste`. (Era "o potencial pinga igual em
///      qualquer lugar", de 2026-10-20 a 2026-10-25.)
///   7c. (2026-10-26) O ESTOQUE ANTIGO SAI DO SAVE, UMA VEZ: pelo `AccountStore.ParaJogador`, um save de antes do banco chega com o
///      potencial oculto do sistema velho e sai com o banco zerado; um ja migrado guarda o banco. Contra-exemplo: o mutante do zerar.
///   8. (2026-10-20) O "VIEW SESSION" DIZ A MEDIA DE GANHO POR SEGUNDO, com o scouter em BP e sem ele em porcentagem. Contra-exemplo:
///      `SessaoSemMediaDeTeste`.
///   10. (2026-12-06, o pedido 296) A RESERVA DA LUTA TAMBEM CONTRA NPC, MAIS DEVAGAR: o soco de producao num NPC que revidou marca a troca (no
///      que nao revida nao, no bicho nao, e o golpe levado nao); a reserva enche a `GainKnobs.ReservaNoPve` da do PvP, com as mesmas travas (a
///      barra, o knockback, a luta quente), e nao enche no tique em que a do PvP enche; o soco seguinte a paga em BP, uma vez so, e fora da
///      janela ela se perde. Contra-exemplos: `GainKnobs.PveSemReservaDeTeste` (o jogo de antes) e `GainKnobs.ReservaDoPveNoRitmoDoPvpDeTeste`.
///   11. (2026-12-06, o pedido 300) O CORTE DA SAGA: ate a derrota do Vegeta na Terra todo corpo ganha a porcentagem do admin (padrao 1%) -- no
///      treino, no soco e na succao --, e a queda dele, pelo funil de producao, devolve o ganho inteiro no mesmo tique; o que conta como "passou
///      do Vegeta", quem acerta o corte (a carga, a gravacao, o tique, a limpeza) e a porcentagem. Num processo de bancada o corte nasce
///      desligado (as familias de cima medem o ganho inteiro): esta familia liga `CorteDaSagaNaBancadaDeTeste`.
///   12. (2026-12-07, o pedido 308) O INIMIGO MUITO MAIS FRACO RENDE MENOS: a curva pura (1x com o inimigo a 90% do poder expresso de quem
///      ganha ou mais, uma reta ate o piso de 10% com ele a 10% ou menos) e, pelos caminhos de producao, o soco num NPC fraco, o golpe levado
///      dele, a troca entre jogadores (o forte perde, o fraco fica com o gap), o pacote de ki, o bicho, o NPC que ganha (1), a barra baixada ate
///      o fraco (so a perda da barra), as reservas pelo fator da ultima troca e o mesmo IP intocado. Contra-exemplo: `GainKnobs.InimigoNaoContaDeTeste`.
///   13. (2026-12-07, o pedido 308) O INIMIGO NO LETAL RENDE O DOBRO: o golpe dado e o levado de um NPC no letal, a troca (so dobra pra quem
///      tem o INIMIGO no letal), o fraco e o letal juntos (0,1 x 2) e as reservas; o NPC que ganha continua com 1. (2026-12-08, o pedido
///      322) E o MORTO que ganha fica sem o dobro (13i a 13m): contra o NPC e na troca, batendo e apanhando, nas reservas, com o fraco
///      ainda valendo; e o vivo que bate num morto no letal continua com o dobro.
///   14. (2026-12-07, o pedido 309, com a emenda dos 90%) O BONUS DE INIMIGO MAIS FORTE SO COM O PODER INTEIRO: com a barra em 100% o soco num
///      NPC com o dobro do poder rende 2x; com a barra em 90% ainda conta (sobre o 100%: contra um igual ao 100% nao ha bonus); a 89% e a 50%
///      (contra o dobro do poder em uso e contra o dobro do 100%), relaxado ou escondido, so a perda da barra -- no golpe dado, no levado e na
///      troca; o mestre e o colega continuam com o piso deles; e a varredura da barra de 1% a 100% contra inimigos de 10% a 300% do 100%. Roda
///      antes da 13 (a 13b e a ultima medida). O acerto de ki fica de fora: o `Blast_Gain` tem janela e sorteio proprios, e o multiplicador que
///      ele recebe e a mesma chamada do soco.
///   15. (2026-12-10, o pedido 364) O AQUECIMENTO DO SELF TRAIN: o acumulador escondido do DM (`tmp_activ_gains`) nao rende mais no soco,
///      no passe de T nem no tiro (o tiro chamado direto no `BlastGain`, com o mesmo sorteio); 5 minutos de T pago enchem a barra e avisam
///      uma vez, no tom do aquecido (meditar, ficar parado e o NPC que treina nao enchem); a primeira troca com a barra cheia -- contra NPC
///      ou entre jogadores, os dois lados -- arma 5 minutos de 1,25x no soco e nas reservas, e o save leva a barra e o prazo. Roda antes da 12.
///
/// AS RAZOES SAO DO SOCO, E NAO DO TIRO: o `Attack_Gain` e linear no multiplicador com o estado zerado (o mesmo
/// preparo da `GanhoDeUmSoco`), e por isso 0,1 e 2 se medem como razao. O `Blast_Gain` tem janela de tiro e sorteio
/// proprios, e o tiro se mede como zero ou mais que zero.
///
///     Godot --headless --path . --server --port 8290 --ganhoteste
/// </summary>
public partial class GameServer
{
	private int _gnOk, _gnFalhou;
	private bool _ganhoRodando, _ganhoJaRodou;
	private static readonly string[] ContasDaBancadaDeGanho = ["bancada_ganho_a", "bancada_ganho_b"];

	private void AfirmarGn(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _gnOk++; GD.Print($"[ganho]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _gnFalhou++; GD.PrintErr($"[ganho]   FALHA {nome}   [{detalhe}]"); }
	}

	public void RodarBancadaDeGanho(int porta)
	{
		if (_ganhoRodando || _ganhoJaRodou) return;
		_ganhoRodando = _ganhoJaRodou = true;
		_gnOk = _gnFalhou = 0;
		_pjProximoCorredor = 8;
		_pjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDeProjetil);
		GD.Print("[ganho] ================ DE ONDE O PODER DA LUTA VEM (dono, 2026-10-14) ================");

		const float T = ZoneCollision.TileSize;
		const double bp = 1_000_000;
		var ca = new ClienteCruDeTeste();
		var cb = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, ca, cb);
		try
		{
			ServerPlayer? a = mesa.EntraNoMundo(ca, ContasDaBancadaDeGanho[0], "Lutador");
			ServerPlayer? b = mesa.EntraNoMundo(cb, ContasDaBancadaDeGanho[1], "Rival");
			AfirmarGn("(montagem) os dois clientes entram pela porta e sao JOGADORES -- a troca so existe entre jogadores; a Terra tem mapa",
					  a != null && b != null && EhJogador(a) && EhJogador(b) && _pjMapa != null);
			if (a == null || b == null || _pjMapa == null) return;

			ZoneKey terra = ZonaDaBancadaDeProjetil;
			foreach (ServerPlayer p in new[] { a, b })
				if (p.Zone.Hash != terra.Hash) MoveToZone(p.Id, terra, PontoDeNascimento(terra));
			Vec2 pista = TerraFirmeG12(40);                  // o corredor livre do soco e do tiro
			Vec2 longe = pista + new Vec2(0, 45 * T);        // onde fica quem nao esta na medida
			ServerPlayer n = ForjarV2("SacoDePancada", longe, bp);
			// (2026-12-06, o pedido 300) AS FAMILIAS 1 A 10 MEDEM O GANHO INTEIRO, como sempre mediram: num processo de bancada o corte da saga
			// nasce desligado (`CorteDaSagaValeNesteProcesso`), e so a familia 11 o liga
			AfirmarGn("(montagem) o NPC e um corpo sem dono na tela: NAO e jogador, e contra ele a luta rende 1",
					  !EhJogador(n) && FatorDaLuta(a, n) == 1 && FatorDaLuta(n, a) == 1 && a.Zone.Hash == terra.Hash && b.Zone.Hash == terra.Hash);

			void Estacionar(params ServerPlayer[] quem)
			{
				for (int i = 0; i < quem.Length; i++) quem[i].Pos = longe + new Vec2(6 * T * (i + 1), 0);
			}
			void SemMarca() { a.AlvoId = b.AlvoId = 0; }
			void EsquecerAsTrocas()
			{
				_ultimoAtaque.Remove((a.Id, b.Id));
				_ultimoAtaque.Remove((b.Id, a.Id));
			}
			// UM SOCO DE PRODUCAO EM ALGUEM, com o preparo de todas as medidas desta bancada (o da `GanhoDeUmSoco`, mais
			// o vigor cheio: o `CapCheck` le o folego, e duas medidas com folegos diferentes nao dariam razao). O potencial
			// oculto e zero, menos na familia 7, que o mede. (2026-12-07, o pedido 308) O poder expresso do alvo e `expressoDoAlvo`, e o de quem
			// bate, `expressoDeQuemBate` (1.000 os dois, se nao vierem): a razao do inimigo das familias 12 e 13.
			SocoMedido SocoEm(ServerPlayer quem, ServerPlayer alvo, double potencial = 0, double expressoDoAlvo = 1_000, double expressoDeQuemBate = 1_000)
			{
				SemMarca();
				// O TERCEIRO SAI DA PISTA: quem socou antes ficou parado no comeco dela, e o soco acha o mais perto.
				foreach (ServerPlayer outro in new[] { a, b, n })
					if (outro != quem && outro != alvo) Estacionar(outro);
				PrepararParaMedir(quem, bp);
				quem.Ficha.expressedBP = expressoDeQuemBate;
				quem.Ficha.hiddenpotential = potencial;
				alvo.Altitude = 0;
				alvo.Ficha.expressedBP = expressoDoAlvo;
				double mult = quem.Ficha.FightGainMult(alvo.Ficha, EhMeuMestre(quem, alvo), EhColegaDeMestre(quem, alvo));
				quem.Pos = pista;
				Encostar(quem, alvo, tiles: 1.0);
				string estado = EstadoDeQuemMede(quem);
				Atacar(quem, Protocol.Golpe.Leve);
				return new SocoMedido(quem.Ficha.BP - bp, mult, quem.Combate.Recarga > 0, quem.UltimoAlvo == alvo.Id, estado);
			}

			// ---------------------------------------------------------------- 1. o soco
			GD.Print("[ganho] -- 1) O SOCO: no ar nada, numa parede 0,1 do soco num NPC --");
			SemMarca();
			Estacionar(b, n);
			(double noAr, bool saiuNoAr) = GanhoDoSocoSemAlvo(a, pista, Facing.East, bp);
			AfirmarGn("**SOCAR O AR NAO RENDE BP**: o soco sai (o mesmo `Atacar` do pacote), nao acha ninguem nem nada, e o BP fica onde estava",
					  saiuNoAr && noAr == 0, $"saiu: {saiuNoAr}; ganho {noAr:0.##########}");

			SocoMedido noNpcA = SocoEm(a, n);
			Estacionar(n);
			SocoMedido noNpcB = SocoEm(b, n);
			Estacionar(n);
			AfirmarGn("(montagem) o soco no NPC acerta quem devia e rende BP -- e a regua das razoes abaixo",
					  noNpcA.Acertou && noNpcA.Ganho > 0 && noNpcB.Acertou && noNpcB.Ganho > 0 && Math.Abs(noNpcA.Mult - 1) < 1e-9,
					  $"A: {noNpcA} | B: {noNpcB}");

			Vec2? muro = DeFrenteProMuro(_pjMapa);
			(double naParede, bool saiuNaParede) = muro is { } m1 ? GanhoDoSocoSemAlvo(a, m1, Facing.North, bp) : (0, false);
			double razaoObjeto = noNpcA.Ganho > 0 ? naParede / noNpcA.Ganho : 0;
			AfirmarGn($"**SOCAR UM OBJETO RENDE {GainKnobs.GanhoDeObjeto:0.##} DO SOCO NUM NPC** -- o que menos rende (uma parede de verdade do mapa da Terra)",
					  muro != null && saiuNaParede && Math.Abs(razaoObjeto - GainKnobs.GanhoDeObjeto) < 0.003,
					  $"parede {(muro == null ? "nao achada" : $"{naParede:0.##########}")}; razao {razaoObjeto:0.####}");

			// ---------------------------------------------------------------- 2. jogador contra jogador
			GD.Print("[ganho] -- 2) JOGADOR CONTRA JOGADOR: so numa troca de golpes, e ai rende o dobro --");
			EsquecerAsTrocas();
			SocoMedido semTroca = SocoEm(a, b);
			AfirmarGn("**BATER EM QUEM NAO TE ATACOU NAO RENDE**: o soco no outro jogador sai e chega nele, e o BP de quem bateu fica onde estava",
					  semTroca.Acertou && semTroca.Ganho == 0, $"acertou: {semTroca.Acertou}; ganho {semTroca.Ganho:0.##########}");
			(bool apanhouSemTroca, double ganhoDeQuemApanhouSemTroca) = GanhoDeQuemApanha(a, b, pista, bp);
			AfirmarGn("**APANHAR SEM REVIDAR TAMBEM NAO RENDE**: o golpe ENCOSTA no outro jogador (o corpo dele muda) e ele nao ganha nada",
					  apanhouSemTroca && ganhoDeQuemApanhouSemTroca == 0, $"encostou: {apanhouSemTroca}; ganho {ganhoDeQuemApanhouSemTroca:0.##########}");

			SocoMedido revide = SocoEm(b, a);
			double razaoRevide = noNpcB.Ganho > 0 ? revide.Ganho / noNpcB.Ganho : 0;
			AfirmarGn($"**QUEM REVIDA ESTA NA TROCA, E ELA E O MAIOR GANHO: {GainKnobs.GanhoDaTrocaPvp:0.#}x O SOCO NUM NPC** -- o outro o atacou ha um instante",
					  revide.Acertou && Math.Abs(razaoRevide - GainKnobs.GanhoDaTrocaPvp) < 0.06, $"razao {razaoRevide:0.###}; {revide}");
			SocoMedido naTroca = SocoEm(a, b);
			double razaoTroca = noNpcA.Ganho > 0 ? naTroca.Ganho / noNpcA.Ganho : 0;
			AfirmarGn("...e o primeiro, agora que apanhou de volta, tambem: a troca rende pros dois",
					  naTroca.Acertou && Math.Abs(razaoTroca - GainKnobs.GanhoDaTrocaPvp) < 0.06, $"razao {razaoTroca:0.###}; {naTroca}");
			(bool apanhouNaTroca, double ganhoDeQuemApanhouNaTroca) = GanhoDeQuemApanha(a, b, pista, bp);
			AfirmarGn("...e na troca quem APANHA tambem ganha", apanhouNaTroca && ganhoDeQuemApanhouNaTroca > 0,
					  $"encostou: {apanhouNaTroca}; ganho {ganhoDeQuemApanhouNaTroca:0.##########}");

			_ultimoAtaque[(b.Id, a.Id)] = NowMs() - JanelaDaTrocaMs - 500;
			SocoMedido passou = SocoEm(a, b);
			_ultimoAtaque[(b.Id, a.Id)] = NowMs() - JanelaDaTrocaMs + 500;
			SocoMedido aindaDentro = SocoEm(a, b);
			AfirmarGn($"**A TROCA DURA {GainKnobs.SegundosDaTroca:0} s**: o ataque do outro de {GainKnobs.SegundosDaTroca:0},5 s atras ja nao abre nada; o de {GainKnobs.SegundosDaTroca - 0.5:0.#} s atras ainda abre",
					  passou.Acertou && passou.Ganho == 0 && aindaDentro.Acertou && aindaDentro.Ganho > 0,
					  $"fora: {passou} | dentro: {aindaDentro}");

			Estacionar(b);
			(bool apanhouDoNpc, double ganhoDeQuemApanhouDoNpc) = GanhoDeQuemApanha(n, a, pista, bp);
			AfirmarGn("**APANHAR DE NPC CONTINUA RENDENDO**: o golpe do NPC encosta no jogador, e ele ganha", apanhouDoNpc && ganhoDeQuemApanhouDoNpc > 0,
					  $"encostou: {apanhouDoNpc}; ganho {ganhoDeQuemApanhouDoNpc:0.##########}");
			Estacionar(n);

			// ---------------------------------------------------------------- 3. o ki
			GD.Print("[ganho] -- 3) O KI: so encostando em alguem ou em algo --");
			SemMarca();
			TiroMedido aoVento = UmTiro(a, pista, Facing.East, bp);
			AfirmarGn("**O KI NO VENTO NAO RENDE**: a bola sai, voa o alcance inteiro sem encostar em nada, e o BP nao se mexe -- nem no disparo, nem depois",
					  aoVento.Saiu && aoVento.Morreu && aoVento.NoDisparo == 0 && aoVento.NoFim == 0 && aoVento.Pendentes > 0,
					  aoVento.ToString());

			n.Pos = pista + new Vec2(6 * T, 0);
			n.Facing = Facing.West;
			TiroMedido noNpc = UmTiro(a, pista, Facing.East, bp);
			Estacionar(n);
			AfirmarGn("**O KI QUE ACERTA UM NPC RENDE**, e o ganho do gesto (o `Blast_Gain` do disparo) sai no acerto, com o peso dele",
					  noNpc.Saiu && noNpc.Fim == FimDeProjetil.Acertou && noNpc.NoDisparo == 0 && noNpc.NoFim > 0 && noNpc.Pendentes == 0 && noNpc.Fator == 1,
					  noNpc.ToString());

			Vec2? muro2 = DeFrenteProMuro(_pjMapa);
			TiroMedido naParedeKi = muro2 is { } m2 ? UmTiro(a, m2, Facing.North, bp) : default;
			AfirmarGn($"**O KI NUMA PAREDE RENDE COMO OBJETO**: o pacote do gesto e pago com o peso {GainKnobs.GanhoDeObjeto:0.##}",
					  muro2 != null && naParedeKi.Saiu && naParedeKi.Fim == FimDeProjetil.Cenario && naParedeKi.NoFim > 0
					  && naParedeKi.Pendentes == 0 && Math.Abs(naParedeKi.Fator - GainKnobs.GanhoDeObjeto) < 1e-9,
					  muro2 == null ? "parede nao achada" : naParedeKi.ToString());

			EsquecerAsTrocas();
			b.Pos = pista + new Vec2(6 * T, 0);
			b.Facing = Facing.West;
			a.AlvoId = b.Id;
			TiroMedido noJogador = UmTiro(a, pista, Facing.East, bp, manterMarca: true);
			AfirmarGn("**O KI NUM JOGADOR FORA DA TROCA NAO RENDE**: a bola acerta, e nem o acerto nem o gesto pagam",
					  noJogador.Saiu && noJogador.Fim == FimDeProjetil.Acertou && noJogador.NoFim == 0 && noJogador.Pendentes > 0,
					  noJogador.ToString());

			EsquecerAsTrocas();
			Estacionar(b);
			a.AlvoId = b.Id;
			TiroMedido errou = UmTiro(a, pista, Facing.East, bp, manterMarca: true);
			bool marcadoLonge = Marcado(a) == b && Vec2.Distance(a.Pos, b.Pos) > 40 * T;
			SocoMedido depoisDoTiro = SocoEm(b, a);
			double razaoDepoisDoTiro = noNpcB.Ganho > 0 ? depoisDoTiro.Ganho / noNpcB.Ganho : 0;
			AfirmarGn("**O TIRO ATIRADO NUM JOGADOR MARCADO E ATAQUE, MESMO ERRANDO**: ele nao chegou (o outro estava longe demais), e o soco de volta ja rende o dobro",
					  marcadoLonge && errou.Saiu && errou.Fim != FimDeProjetil.Acertou && depoisDoTiro.Acertou && Math.Abs(razaoDepoisDoTiro - GainKnobs.GanhoDaTrocaPvp) < 0.06,
					  $"{errou}; razao do soco de volta {razaoDepoisDoTiro:0.###}");

			// ---------------------------------------------------------------- 4. os contra-exemplos
			GD.Print("[ganho] -- 4) OS CONTRA-EXEMPLOS: cada regra antiga de volta --");
			SemMarca();
			Estacionar(b, n);
			GainKnobs.SocoNoArRendeDeTeste = true;
			(double noArDeAntes, bool saiuNoArDeAntes) = GanhoDoSocoSemAlvo(a, pista, Facing.East, bp);
			GainKnobs.SocoNoArRendeDeTeste = false;
			AfirmarGn("(defeito injetado: o soco no ar de antes) **SOCAR O VENTO RENDE BP**. A prova do soco no ar sabe reprovar",
					  saiuNoArDeAntes && noArDeAntes > 0, $"saiu: {saiuNoArDeAntes}; ganho {noArDeAntes:0.##########}; {EstadoDeQuemMede(a)}");

			GainKnobs.KiRendeNoDisparoDeTeste = true;
			TiroMedido aoVentoDeAntes = UmTiro(a, pista, Facing.East, bp);
			GainKnobs.KiRendeNoDisparoDeTeste = false;
			AfirmarGn("(defeito injetado: o ki de antes) **A BOLA QUE NAO ACERTA NADA RENDE NO DISPARO**. A prova do ki no vento sabe reprovar",
					  aoVentoDeAntes.Saiu && aoVentoDeAntes.NoDisparo > 0, aoVentoDeAntes.ToString());

			EsquecerAsTrocas();
			GainKnobs.PvpSemTrocaDeTeste = true;
			SocoMedido semTrocaDeAntes = SocoEm(a, b);
			GainKnobs.PvpSemTrocaDeTeste = false;
			double razaoDeAntes = noNpcA.Ganho > 0 ? semTrocaDeAntes.Ganho / noNpcA.Ganho : 0;
			AfirmarGn("(defeito injetado: o PvP de antes) **BATER EM QUEM NAO REVIDA RENDE COMO NUM NPC**. A prova da troca sabe reprovar",
					  semTrocaDeAntes.Acertou && Math.Abs(razaoDeAntes - 1) < 0.03, $"razao {razaoDeAntes:0.###}; {semTrocaDeAntes}");

			// ---------------------------------------------------------------- 5. o ritmo do jogo
			// O dono (2026-10-16): *"diminuir os ganhos em 20x do jogo em si"*; e (2026-10-23), junto do morto que passou a sentir o peso e a
			// gravidade: *"suba o bp gain em 10x (tinha dividido por 20 antes entao agr seria so dividido por 2)"*. O MESMO soco de producao no
			// NPC, medido na taxa do jogo e na do DM (`BPTickDoDm`): a do DM rende 2x a de agora. O 2 e o do dono, escrito AQUI (a regua nao le o
			// `BPTick` que confere). Contra-exemplo: o ritmo de 2026-10-16 (`BPTickDoDm / 20`), posto no mesmo campo -- a mesma regua REPROVA.
			GD.Print("[ganho] -- 5) O RITMO DO JOGO: o ganho de BP a metade do do DM (dono, 2026-10-23; de 2026-10-16 a 2026-10-23, 20x menor) --");
			Estacionar(b);
			double ritmo = GainKnobs.BPTick;
			SocoMedido SocoNoRitmo(double taxa)
			{
				GainKnobs.BPTick = taxa;
				try { return SocoEm(a, n); }
				finally { GainKnobs.BPTick = ritmo; Estacionar(n); }
			}
			SocoMedido agora = SocoNoRitmo(ritmo);
			SocoMedido doDm = SocoNoRitmo(GainKnobs.BPTickDoDm);
			SocoMedido de1016 = SocoNoRitmo(GainKnobs.BPTickDoDm / 20);
			double vezes = agora.Ganho > 0 ? doDm.Ganho / agora.Ganho : 0;
			double vezesDeAntes = de1016.Ganho > 0 ? doDm.Ganho / de1016.Ganho : 0;
			AfirmarGn("**O GANHO DE BP E A METADE DO DO DM** (*\"tinha dividido por 20 antes entao agr seria so dividido por 2\"*): o mesmo soco no mesmo NPC "
					  + "rende metade do que rende com a taxa global do DM -- dez vezes o de 2026-10-16",
					  agora.Acertou && doDm.Acertou && agora.Ganho > 0 && Math.Abs(vezes - 2) < 0.05,
					  $"agora {agora.Ganho:0.##########} | na taxa do DM {doDm.Ganho:0.##########} | {vezes:0.###}x");
			AfirmarGn("(defeito injetado: o ritmo de 2026-10-16, a taxa do DM / 20) o mesmo soco rende um vinte avos do do DM -- a regua de cima REPROVA",
					  de1016.Acertou && Math.Abs(vezesDeAntes - 2) >= 0.05 && Math.Abs(vezesDeAntes - 20) < 0.5,
					  $"de 2026-10-16 {de1016.Ganho:0.##########} | {vezesDeAntes:0.###}x");

			// ---------------------------------------------------------------- 6. o lugar multiplica o tique
			// O dono (2026-10-16): *"em 1x gravidade diz 4,8x e em 10x diz 15,63x oq daria uma grande diferença, pq eu lembro q no DM esses
			// valores realmente multiplicavam o bp gain e aqui deveria ser assim tb"*. UM MINUTO de treino pelo `Treinar` de producao (300
			// passadas, o `TickFichas` a 5 Hz) com tudo que nao e o lugar congelado -- o preparo da `--salateste` (`OQuantoRendeDeVerdade`) --
			// e o potencial oculto em ZERO: desde 2026-10-20 ele pinga igual em qualquer lugar (a familia 7 o mede), e aqui se mede o que o
			// lugar multiplica, o esforco.
			GD.Print("[ganho] -- 6) A GRAVIDADE E O PESO MULTIPLICAM O TIQUE, E A ACLIMATACAO E PODER: o painel diz o que o treino paga (dono, 2026-10-16) --");
			Estacionar(b, n);
			// `pesoMaximoEmLimites`: o maximo do peso em vezes o limite do corpo NESTA gravidade (o "100" vira essa razao); zero = o dobro do
			// limite, a escala do verbo. (2026-10-23) A familia 7 o usa: a 500x o "100" do peso de sempre e 1000x o limite, e acima de 8x o
			// treino nao rende mais nada (`Fighter.PesoDemaisPraTreinar`) -- o "peso no teto" dela passou a ser o do teto do GANHO (8x).
			(double Bp, double Painel, double Banco) UmMinuto(double gravidade, double maestria, string peso = "0", bool meditando = false,
												double potencial = 0, double bpDePartida = 0, int passadas = 300, double pesoMaximoEmLimites = 0)
			{
				Fighter f = a.Ficha;
				PrepararParaMedir(a, bpDePartida > 0 ? bpDePartida : bp);
				// AS FAMILIAS DE CIMA SOCARAM: o corpo ainda esta "em briga", e a briga interrompe o treino (`PorQueNaoTreinaNemMedita`).
				a.Combate.LutandoDeVerdade = a.Combate.EmCombate = a.Combate.BrigandoComAlguem = 0;
				f.IsInFight = false;
				f.Tick(agoraMs: NowMs());          // o recorde do corpo pro peso (`weight_cap_hw`) sai do `WeightTick`
				f.hiddenpotential = potencial;
				f.UPMod = 1e6;                     // o teto pessoal fora da conta (ver a `--salateste`)
				f.bp_milestone_mult = 1;
				f.BPBuffer = 0;
				f.Gaintimer = 0;
				f.Planetgrav = gravidade;
				f.gravmult = 0;
				f.GravMastered = maestria;
				f.zoneGainMult = 1;
				// (2026-10-18) os pesos de bancada sao um ITEM, com o maximo no id (o dobro do limite do corpo -- a escala do verbo)
				string pesos = Jandirus.Core.Items.PesoDeTreino.IdDe(pesoMaximoEmLimites > 0
					? f.weight_cap_hw * pesoMaximoEmLimites / Math.Max(gravidade, 1)
					: f.weight_cap_hw * GainKnobs.WeightItemCapMult, "");
				a.Mochila.Guardar(pesos);
				AjustarPeso(a, pesos, peso);
				f.Statify();
				f.PowerLevel();                    // o teto pessoal com o UPMod novo, e o `WeightTick` com o peso novo
				f.stamina = f.maxstamina;
				f.Statify();                       // o `StamBPGainMod` no teto
				f.train = !meditando;
				f.med = meditando;
				double painel = f.MultiplicadorDeGanho();
				double antes = f.BP;
				for (int i = 0; i < passadas; i++)
				{
					f.stamina = f.maxstamina;      // o treino cansa (`PagarOVigorDoTreino`), e o folego nao e o assunto
					Treinar(a);
				}
				double ganho = f.BP - antes;
				f.train = f.med = false;
				AjustarPeso(a, pesos, "0");
				a.Mochila.Tirar(pesos);
				return (ganho, painel, f.hiddenpotential - potencial);   // (2026-10-26) o que o minuto guardou no banco
			}
			static double Vezes(double x, double y) => y > 0 ? x / y : 0;
			static bool Bate(double real, double esperado) => esperado > 0 && Math.Abs(real / esperado - 1) < 0.02;

			// (2026-10-21) O VIGOR ENTROU NO PAINEL (dono: *"coloque no bp gain no painel esse multiplicador de vigor, pros jogadores
			// saberem"*). Sem gravidade, sem peso e fora da Sala o painel diz SO o vigor: 1,25x de tanque cheio (o `UmMinuto` enche o
			// tanque) e 1x pela metade -- o "sem nada, 1x" de 2026-10-16. A raca (`Egains`) continua paga so no tique: e do corpo.
			double PainelComOTanqueEm(double fracao)
			{
				Fighter f = a.Ficha;
				double guardado = f.stamina;
				f.stamina = f.maxstamina * fracao;
				f.Statify();
				double p = f.MultiplicadorDeGanho();
				f.stamina = guardado;
				f.Statify();
				return p;
			}
			var em1 = UmMinuto(1, 1);
			double meioTanque = PainelComOTanqueEm(0.5);   // logo depois do de 1x: o corpo ainda esta sem gravidade, sem peso e fora da Sala
			var em10 = UmMinuto(10, 10);
			var em100 = UmMinuto(100, 100);
			AfirmarGn("**SEM NADA, O PAINEL DIZ SO O VIGOR** (dono, 2026-10-21: *\"coloque no bp gain no painel esse multiplicador de vigor\"*): de tanque cheio 1,25x, e pela metade 1x (*\"o bp gain mais baixo quando vc n tem aclimation nem nada deveria ser 1x\"*)",
					  Math.Abs(em1.Painel - 1.25) < 1e-9 && Math.Abs(meioTanque - 1) < 1e-9, $"cheio {em1.Painel:0.###}x; metade {meioTanque:0.###}x");
			AfirmarGn("**TREINAR EM 10x RENDE 10x O DE 1x** -- e o painel diz o mesmo: o numero da tela e o que o tique paga",
					  Bate(Vezes(em10.Bp, em1.Bp), 10) && Bate(Vezes(em10.Painel, em1.Painel), 10),
					  $"1x: {em1.Bp:0.####} BP/min, painel {em1.Painel:0.##}x | 10x: {em10.Bp:0.####} BP/min, painel {em10.Painel:0.##}x | {Vezes(em10.Bp, em1.Bp):0.###}x");
			AfirmarGn("...e em 100x, 100x", Bate(Vezes(em100.Bp, em1.Bp), 100) && Bate(Vezes(em100.Painel, em1.Painel), 100),
					  $"{Vezes(em100.Bp, em1.Bp):0.###}x; painel {Vezes(em100.Painel, em1.Painel):0.###}x");

			var aclimatado = UmMinuto(1, 10);
			// (2026-10-21) o painel de quem domina e o MESMO de quem nao domina (e nao mais "1x": o vigor cheio esta nos dois)
			AfirmarGn("**A ACLIMATACAO NAO MEXE NO GANHO** (*\"fora isso ele n deveria dar ganho de bp eterno\"*): dominando 10x, treinar em 1x rende o mesmo que sem dominar -- e o painel diz o mesmo",
					  Bate(Vezes(aclimatado.Bp, em1.Bp), 1) && Math.Abs(aclimatado.Painel - em1.Painel) < 1e-9,
					  $"{Vezes(aclimatado.Bp, em1.Bp):0.###}x; painel {aclimatado.Painel:0.###}x contra {em1.Painel:0.###}x");

			// ...ELA E PODER: o `gravFelt` do DM (soma na base), e o pacote da aba de Formas o leva (a linha "Aclimatado")
			double PoderAclimatado(double maestria)
			{
				a.Ficha.Planetgrav = 1;
				a.Ficha.gravmult = 0;
				a.Ficha.GravMastered = maestria;
				a.Ficha.Statify();
				a.Ficha.PowerLevel();
				var ouvidos = new List<Protocol.AtributosState>();
				List<Protocol.AtributosState>? escutaAntes = EscutaDeAtributos;
				EscutaDeAtributos = ouvidos;
				try { a.SigAtributos = ""; MandarAtributos(a); }
				finally { EscutaDeAtributos = escutaAntes; }
				return ouvidos.Count > 0 ? ouvidos[^1].Aclimatacao : -1;
			}
			double doGravFelt = Jandirus.Core.Stats.StatCurves.GravFelt(10, 1);
			double noFio = PoderAclimatado(10);
			AfirmarGn($"**...ELA E PODER**: dominando 10x num chao de 1x o corpo ganha +{(doGravFelt - 1) * 100:0}% na base (o `gravFelt`), e o pacote da aba de Formas leva o bonus",
					  Math.Abs(a.Ficha.gravBuff - doGravFelt) < 1e-6 && Math.Abs(noFio - doGravFelt) < 1e-3, $"gravBuff {a.Ficha.gravBuff:0.####}; no fio {noFio:0.####}");
			double semDominio = PoderAclimatado(1);
			AfirmarGn("...e sem dominar mais que o chao, o pacote leva 1 (a linha da aba nao existe)", Math.Abs(semDominio - 1) < 1e-6, $"{semDominio:0.####}");

			var comPeso = UmMinuto(1, 1, "50");
			AfirmarGn("**O PESO PAGA**: no limite do corpo (50% do peso maximo, razao 1) o treino rende 2x -- e o painel diz 2x",
					  Bate(Vezes(comPeso.Bp, em1.Bp), 2) && Bate(Vezes(comPeso.Painel, em1.Painel), 2),
					  $"{Vezes(comPeso.Bp, em1.Bp):0.###}x; painel {Vezes(comPeso.Painel, em1.Painel):0.###}x");

			var medita1 = UmMinuto(1, 1, meditando: true);
			var medita10 = UmMinuto(10, 10, meditando: true);
			AfirmarGn("**MEDITAR EM 10x RENDE 10x O DE 1x** (a gravidade multiplica a meditacao tambem; o painel e do treino, que leva ainda o peso e a zona)",
					  medita1.Bp > 0 && Bate(Vezes(medita10.Bp, medita1.Bp), 10), $"{medita1.Bp:0.####} -> {medita10.Bp:0.####} BP/min ({Vezes(medita10.Bp, medita1.Bp):0.###}x)");

			var noEspaco = UmMinuto(0, 1);
			AfirmarGn("no ESPACO (gravidade zero) o treino rende o de 1x: a gravidade nao ajuda, mas nao zera",
					  Bate(Vezes(noEspaco.Bp, em1.Bp), 1), $"{Vezes(noEspaco.Bp, em1.Bp):0.###}x");

			// A LUTA: o mesmo soco de producao no mesmo NPC, em 10x e em 1x (a bancada roda num quadro so: nada reescreve a gravidade no meio)
			a.Ficha.Planetgrav = 10;
			a.Ficha.GravMastered = 10;
			SocoMedido soco10 = SocoEm(a, n);
			Estacionar(n);
			a.Ficha.Planetgrav = 1;
			a.Ficha.GravMastered = 1;
			SocoMedido soco1 = SocoEm(a, n);
			Estacionar(n);
			AfirmarGn("**LUTAR EM 10x RENDE 10x**: o mesmo soco de producao no mesmo NPC",
					  soco10.Acertou && soco1.Acertou && Bate(Vezes(soco10.Ganho, soco1.Ganho), 10),
					  $"1x {soco1.Ganho:0.##########} | 10x {soco10.Ganho:0.##########} | {Vezes(soco10.Ganho, soco1.Ganho):0.###}x");

			GainKnobs.GravidadeNaoMultiplicaDeTeste = true;
			try
			{
				var comODefeito = UmMinuto(10, 10);
				AfirmarGn("(defeito injetado: a gravidade nao multiplica -- o jogo de antes) treinar em 10x rende o mesmo que em 1x: a queixa do dono, com o painel ainda dizendo 10x",
						  Bate(Vezes(comODefeito.Bp, em1.Bp), 1), $"{Vezes(comODefeito.Bp, em1.Bp):0.###}x");
			}
			finally { GainKnobs.GravidadeNaoMultiplicaDeTeste = false; }

			// ---------------------------------------------------------------- 7. o banco do potencial (2026-10-26)
			// O dono (o pedido 95, 2026-10-25): *"o potencial crescia quando vc treinava e ele n pingava no seu bp ele acumulava"* -- o DU. O
			// potencial guardado NAO PINGA MAIS: o mesmo minuto com dez vezes o BP de potencial rende o MESMO que sem nenhum, no treino, na
			// meditacao e no soco (de 2026-10-20 a 2026-10-25 ele pingava cru, sem o lugar; antes disso, com o lugar -- os 20 bilhoes). E
			// cada ganho GUARDA de 20 a 40% de si no banco (`Fighter.GanhoDeAtividade`), 30 a 60% na classe Prodigial (1,5x, o dono).
			GD.Print("[ganho] -- 7) O BANCO DO POTENCIAL: ele nao pinga mais, e todo ganho guarda de 20 a 40% de si (dono, 2026-10-25) --");
			const double potencialAlto = 10 * bp;
			// (2026-10-23) O PESO NO TETO E O DO GANHO, 8x: a 500x o "100" do peso de sempre e 1000x o limite do corpo, e acima de 8x o treino nao
			// rende nada (dono: *"vc nem conseguiria treinar assim"*). Aqui o "100" e 6x o limite -- o `weight` no teto (8x), e abaixo do corte.
			const double TetoDoGanho = 6;
			static bool Entre(double x, double de, double ate) => x >= de - 1e-9 && x <= ate + 1e-9;
			double PingoNoTreino(double gravidade, string peso, double limites = 0) =>
				UmMinuto(gravidade, gravidade, peso, potencial: potencialAlto, passadas: 100, pesoMaximoEmLimites: limites).Bp
				- UmMinuto(gravidade, gravidade, peso, passadas: 100, pesoMaximoEmLimites: limites).Bp;
			double PingoMeditando(double gravidade) =>
				UmMinuto(gravidade, gravidade, meditando: true, potencial: potencialAlto).Bp - UmMinuto(gravidade, gravidade, meditando: true).Bp;
			double PingoNoSoco(double gravidade)
			{
				a.Ficha.Planetgrav = gravidade;
				a.Ficha.GravMastered = gravidade;
				SocoMedido com = SocoEm(a, n, potencialAlto);
				Estacionar(n);
				SocoMedido sem = SocoEm(a, n);
				Estacionar(n);
				return com.Acertou && sem.Acertou ? com.Ganho - sem.Ganho : double.NaN;
			}
			// O CASO DO RELATO (2026-10-20), de ponta a ponta: 1B de BP com o potencial de quem comprou as tres skills com 1B (14x o BP),
			// UMA HORA de `Treinar` de producao (18.000 passadas) a 500x com o peso no teto e o folego sempre cheio (o do morto). Roda por
			// ULTIMO: o recorde do corpo pro peso (`weight_cap_hw`) nunca desce, e o de 1B ficaria nas medidas seguintes.
			double UmaHoraDoRelato() => UmMinuto(500, 500, "100", potencial: 14e9, bpDePartida: 1e9, passadas: 18_000, pesoMaximoEmLimites: TetoDoGanho).Bp;

			double treino1 = PingoNoTreino(1, "0"), treino500 = PingoNoTreino(500, "100", TetoDoGanho);
			double med1 = PingoMeditando(1), med500 = PingoMeditando(500), soco1Oculto = PingoNoSoco(1), soco500Oculto = PingoNoSoco(500);
			double semNada = UmMinuto(1, 1, passadas: 100).Bp;
			bool Zero(double x) => !double.IsNaN(x) && Math.Abs(x) <= 1e-6 * Math.Max(semNada, 1);
			AfirmarGn("**O POTENCIAL GUARDADO NAO PINGA MAIS NO BP** (o DU, o dono): no treino em 1x e a 500x com o peso no teto, meditando em 1x e a 500x, e no soco em 1x e a 500x, o mesmo minuto com dez vezes o BP de potencial rende O MESMO que sem nenhum",
					  Zero(treino1) && Zero(treino500) && Zero(med1) && Zero(med500) && Zero(soco1Oculto) && Zero(soco500Oculto),
					  $"treino {treino1:0.####}/{treino500:0.####}, meditando {med1:0.####}/{med500:0.####}, soco {soco1Oculto:0.####}/{soco500Oculto:0.####}");
			var esforco500 = UmMinuto(500, 500, "100", pesoMaximoEmLimites: TetoDoGanho);
			AfirmarGn("...e o ESFORCO, no mesmo lugar, continua pagando o que o painel diz: 500x de gravidade com o peso no teto (8x) = 4000x o de 1x",
					  Bate(Vezes(esforco500.Bp, em1.Bp), 4000) && Bate(Vezes(esforco500.Painel, em1.Painel), 4000),
					  $"{Vezes(esforco500.Bp, em1.Bp):0.#}x; painel {esforco500.Painel:0.##}x");

			var guardaTreino = UmMinuto(1, 1);
			var guardaMedita = UmMinuto(1, 1, meditando: true);
			SocoMedido socoGuarda = SocoEm(a, n);
			double bancoDoSoco = a.Ficha.hiddenpotential;
			Estacionar(n);
			AfirmarGn("**...E TODO GANHO GUARDA DE 20 A 40% DE SI NO BANCO** (`unusedPotential += gain * rand(0.2, 0.4)` do DU): um minuto de treino, um de meditacao e um soco",
					  guardaTreino.Bp > 0 && Entre(guardaTreino.Banco / guardaTreino.Bp, 0.2, 0.4)
					  && guardaMedita.Bp > 0 && Entre(guardaMedita.Banco / guardaMedita.Bp, 0.2, 0.4)
					  && socoGuarda.Acertou && socoGuarda.Ganho > 0 && Entre(bancoDoSoco / socoGuarda.Ganho, 0.2, 0.4),
					  $"treino {guardaTreino.Banco / Math.Max(guardaTreino.Bp, 1e-12):P1}, meditando {guardaMedita.Banco / Math.Max(guardaMedita.Bp, 1e-12):P1}, "
					  + $"soco {bancoDoSoco / Math.Max(socoGuarda.Ganho, 1e-12):P1}");
			string classeDeAntes = a.Ficha.Class;
			a.Ficha.Class = "Prodigial";
			(double Bp, double Painel, double Banco) doProdigial;
			try { doProdigial = UmMinuto(1, 1); }
			finally { a.Ficha.Class = classeDeAntes; }
			// A MEDIA, E NAO A FAIXA DE CADA GANHO: o minuto sao 300 ganhos, e a fracao guardada de cada um (30 a 60%) se MEDIA em ~45%. A
			// regua era "entre 30% e 60%", que a classe comum tambem passa -- a media dela e ~30%, na beirada (a contraprova de 2026-10-26
			// passou batido assim). 40 a 50% e o meio da do Prodigial, com folga de dez desvios da media de 300 sorteios.
			AfirmarGn("**...E O PRODIGIAL ENCHE 1,5x** (o dono, 2026-10-26: *\"faz ele encher o banco 1,5x\"*): cada ganho guarda de 30 a 60% de si, "
					  + "e o minuto inteiro (300 ganhos) guarda em media 45% -- 1,5x os 30% da classe comum",
					  doProdigial.Bp > 0 && Entre(doProdigial.Banco / doProdigial.Bp, 0.4, 0.5), $"{doProdigial.Banco / Math.Max(doProdigial.Bp, 1e-12):P1}");
			Fighter.PotencialSemBancoDeTeste = true;
			try
			{
				var semBanco = UmMinuto(1, 1);
				AfirmarGn("(defeito injetado: o ganho nao guarda) o minuto de treino nao poe nada no banco -- a regua de cima REPROVA",
						  semBanco.Bp > 0 && semBanco.Banco == 0, $"banco {semBanco.Banco:0.####}");
			}
			finally { Fighter.PotencialSemBancoDeTeste = false; }

			double hora = UmaHoraDoRelato();
			AfirmarGn("**O CASO DO RELATO** (2026-10-20): 1B com 14B de potencial guardado, uma hora de treino a 500x com o peso no teto e o folego do morto -- sobe so o esforco (menos de 500M), e nao os 13B de 2026-10-20",
					  hora > 0 && hora < 500e6, $"+{hora:N0} de BP na hora");
			AplicarGravidade(a);   // a gravidade do chao de volta

			// ---------------------------------------------------------------- 7c. o estoque antigo sai do save (2026-10-26)
			// O dono: *"n esqueça claro de remover todo codigo antigo do hidden potential antigo, so mantendo o atual"* -- e, perguntado,
			// zerar o que os saves de antes traziam. Pelo funil do login (`AccountStore.ParaJogador`), com uma ficha propria (o save
			// aponta pra ficha do corpo, e esta nao pode mexer nela): a de antes do banco (o campo novo falso) chega com 5B de estoque
			// velho; a ja migrada, com 300 no banco.
			{
				ServerPlayer Logar(double estoque, bool jaMigrado)
				{
					CharacterSave s = AccountStore.DeJogador(a, NowMs());
					s.Ficha = new Fighter { Name = a.Name, Race = a.Ficha.Race, BP = a.Ficha.BP, hiddenpotential = estoque, potencialAntigoZerado = jaMigrado };
					var volta = new ServerPlayer { Id = a.Id, Peer = null, Conta = a.Conta, Slot = a.Slot };
					AccountStore.ParaJogador(s, volta);
					return volta;
				}
				ServerPlayer deAntes = Logar(5e9, false), migrado = Logar(300, true);
				AfirmarGn("**O POTENCIAL OCULTO ANTIGO SAI DO SAVE, UMA VEZ** (o dono, 2026-10-26: zerar o estoque do sistema velho): o save de antes do banco chega com 5B e entra com o banco zerado (e marcado); o ja migrado entra com os 300 do banco",
						  deAntes.Ficha.hiddenpotential == 0 && deAntes.Ficha.potencialAntigoZerado && migrado.Ficha.hiddenpotential == 300,
						  $"de antes {deAntes.Ficha.hiddenpotential:0} (marcado {deAntes.Ficha.potencialAntigoZerado}); migrado {migrado.Ficha.hiddenpotential:0}");
			}

			// ---------------------------------------------------------------- 7b. sem o freio de 1 bi
			// O dono (2026-10-24): *"tira o debuff de bp gains acima de 1b"*. O `CapCheck` multiplicava todo ganho acima de 1B por
			// `1B / BP` (`Fighter.BpGainSoftcap`, na forca `BpGainSoftStrength` = 1): a 10B, um decimo. O treino deste port e LINEAR (a base
			// nao le o BP), entao o mesmo minuto a 2,5B e a 10B tem de render o MESMO -- e com o freio de volta, o de 10B rende um quarto do
			// de 2,5B. Um minuto de aquecimento no BP mais alto antes: os marcos de ascensao que o tique de producao cruza (`Treinar`) ficam
			// todos vistos e nao mexem nas duas medidas.
			GD.Print("[ganho] -- 7b) SEM O FREIO DE 1 BI: o mesmo treino rende o mesmo em qualquer BP (dono, 2026-10-24) --");
			UmMinuto(1, 1, bpDePartida: 1e10);
			var minutoEm2B5 = UmMinuto(1, 1, bpDePartida: 2.5e9);
			var minutoEm10B = UmMinuto(1, 1, bpDePartida: 1e10);
			AfirmarGn("**SEM O FREIO DE 1 BI** (dono, 2026-10-24: *\"tira o debuff de bp gains acima de 1b\"*): o mesmo minuto de treino rende o MESMO a 2,5B e a 10B -- e nao um quarto",
					  minutoEm2B5.Bp > 0 && Bate(minutoEm10B.Bp, minutoEm2B5.Bp),
					  $"2,5B: +{minutoEm2B5.Bp:N0} | 10B: +{minutoEm10B.Bp:N0} ({Vezes(minutoEm10B.Bp, minutoEm2B5.Bp):0.###}x)");
			double forcaDoFreio = Fighter.BpGainSoftStrength;
			Fighter.BpGainSoftStrength = 1;
			try
			{
				var freado10B = UmMinuto(1, 1, bpDePartida: 1e10);
				var freado2B5 = UmMinuto(1, 1, bpDePartida: 2.5e9);
				AfirmarGn("(defeito injetado: o freio de antes, `Fighter.BpGainSoftStrength` = 1) a 10B o minuto rende um quarto do de 2,5B -- a regua de cima REPROVA",
						  freado2B5.Bp > 0 && Bate(freado10B.Bp, freado2B5.Bp * 0.25),
						  $"2,5B: +{freado2B5.Bp:N0} | 10B: +{freado10B.Bp:N0} ({Vezes(freado10B.Bp, freado2B5.Bp):0.###}x)");
			}
			finally { Fighter.BpGainSoftStrength = forcaDoFreio; }
			AplicarGravidade(a);

			// ---------------------------------------------------------------- 8. a media da sessao de treino
			// O dono (2026-10-20): *"adicione com isso no training session ao clicar em view session a media de ganhos de bp por segundo"*.
			// Pelo verbo de producao (`VerboSessao`, o do "sessao_ver"): a sessao comecou ha 100 s e o BP subiu 500 -- com o scouter, 5 por
			// segundo; sem ele, 0,05% do BP do comeco em 100 s, 0,0005% por segundo.
			GD.Print("[ganho] -- 8) O VIEW SESSION DIZ HA QUANTO TEMPO A SESSAO CORRE E A MEDIA DE GANHO POR SEGUNDO (dono, 2026-10-20) --");
			Protocol.Poder poderesAntes = a.Poderes;
			try
			{
				string Relatorio() => string.Join(" | ", Ouvir(() => VerboSessao(a, nova: false)));
				PorBp(a, bp);
				VerboSessao(a, nova: true);
				a.SessaoDesdeMs = NowMs() - 100_000;
				a.Ficha.BP = bp + 500;
				a.Poderes |= Protocol.Poder.Scouter;
				string comScouter = Relatorio();
				string cincoPorSegundo = $"{NumeroDaMedia(5)} por segundo";
				AfirmarGn("**O VIEW SESSION DIZ A MEDIA POR SEGUNDO** (*\"a media de ganhos de bp por segundo\"*): +500 de BP em 1 min 40 s, com o scouter, e 5 por segundo",
						  comScouter.Contains(cincoPorSegundo) && comScouter.Contains("1 min 40 s") && comScouter.Contains("500"), comScouter);
				a.Poderes &= ~Protocol.Poder.Scouter;
				string semScouter = Relatorio();
				AfirmarGn("...e sem o scouter, em porcentagem do BP do comeco (o sigilo do resto da frase): 0,05% em 100 s, 0,0005% por segundo",
						  semScouter.Contains($"{NumeroDaMedia(0.0005)}% por segundo") && !semScouter.Contains(cincoPorSegundo), semScouter);

				a.Poderes |= Protocol.Poder.Scouter;
				SessaoSemMediaDeTeste = true;
				try
				{
					string deAntes = Relatorio();
					AfirmarGn("(defeito injetado: o View Session de antes) a frase diz o ganho e nao a media. A prova da media sabe reprovar",
							  deAntes.Contains("500") && !deAntes.Contains("por segundo"), deAntes);
				}
				finally { SessaoSemMediaDeTeste = false; }
			}
			finally
			{
				a.Poderes = poderesAntes;
				a.EmSessao = false;
			}

			// ---------------------------------------------------------------- 9. lutar de verdade x o spar relaxado
			// O dono (2026-10-28, o pedido 148): *"Atualmente o meta de treinar é ficar relaxed e mirar nos braços pro spar durar mais e desligar
			// knock back, vamos fazer com q lutar com 100% de poder, kock back ligado etc, deem mais bp"*. O golpe pelo soco de producao, a reserva
			// pelo tique de producao (`CuidarDaReservaDaLuta`), com o relogio da troca escrito a mao (a bancada roda num quadro so).
			GD.Print("[ganho] -- 9) LUTAR DE VERDADE RENDE MAIS QUE O SPAR RELAXADO: a barra no golpe da troca, e a reserva da luta (dono, 2026-10-28) --");
			try
			{
				double unidade = noNpcA.Ganho;   // o soco num NPC: a regua de todas as razoes desta familia
				bool Perto(double medido, double esperado) => esperado > 0 && Math.Abs(medido / esperado - 1) < 0.03;

				SocoMedido NaTroca(double barra, bool relaxado)
				{
					a.Ficha.powerMod = barra;
					a.Ficha.relaxado = relaxado;
					_ultimoAtaque[(b.Id, a.Id)] = NowMs();   // o outro o atacou ha um instante: a troca esta viva
					return SocoEm(a, b);
				}
				double Razao(SocoMedido s) => unidade > 0 ? s.Ganho / unidade : 0;
				SocoMedido cheio = NaTroca(1, false), metade = NaTroca(0.5, false), noPiso = NaTroca(0.01, false), relaxado = NaTroca(1, true);
				double piso = GainKnobs.GanhoDaTrocaPvp * GainKnobs.TrocaNoPiso;
				double meio = GainKnobs.GanhoDaTrocaPvp * (GainKnobs.TrocaNoPiso + (1 - GainKnobs.TrocaNoPiso) * (0.5 - 0.01) / 0.99);
				AfirmarGn($"9a. COM O PODER INTEIRO o golpe da troca rende o de sempre: {GainKnobs.GanhoDaTrocaPvp:0.#}x o soco num NPC",
						  cheio.Acertou && Perto(Razao(cheio), GainKnobs.GanhoDaTrocaPvp), $"razao {Razao(cheio):0.###}; {cheio}");
				AfirmarGn($"9b. **RELAXADO, O GOLPE DA TROCA RENDE {GainKnobs.TrocaNoPiso:0.##} DO DE SEMPRE** (*\"o treino em relaxed deveria ser nerfado "
						  + "bastante\"*) -- e com a barra no piso (1%), o mesmo",
						  relaxado.Acertou && noPiso.Acertou && Perto(Razao(relaxado), piso) && Perto(Razao(noPiso), piso),
						  $"relaxado {Razao(relaxado):0.###}, a 1% {Razao(noPiso):0.###} (esperado {piso:0.###})");
				AfirmarGn("9c. **...E NO MEIO, UMA RETA PELA BARRA** (*\"quanto menor o % de poder liberado menor os ganhos\"*): a 50%, "
						  + $"{meio:0.###}x o soco num NPC", metade.Acertou && Perto(Razao(metade), meio), $"razao {Razao(metade):0.###}");

				double Apanhou(bool bRelaxado, bool aRelaxado)
				{
					a.Ficha.powerMod = b.Ficha.powerMod = 1;
					a.Ficha.relaxado = aRelaxado;
					b.Ficha.relaxado = bRelaxado;
					_ultimoAtaque[(b.Id, a.Id)] = NowMs();   // quem apanha atacou ha um instante: os dois estao na troca
					(bool encostou, double ganho) = GanhoDeQuemApanha(a, b, pista, bp);
					return encostou ? ganho : -1;
				}
				double apanhaInteiro = Apanhou(false, false), apanhaRelaxado = Apanhou(true, false), apanhaDeRelaxado = Apanhou(false, true);
				AfirmarGn($"9d. **QUEM APANHA GANHA PELA PROPRIA BARRA**: relaxado, o golpe que leva rende {GainKnobs.TrocaNoPiso:0.##} -- e o golpe de quem bate "
						  + "relaxado rende o de sempre a quem esta com o poder inteiro",
						  apanhaInteiro > 0 && Perto(apanhaRelaxado, apanhaInteiro * GainKnobs.TrocaNoPiso) && Perto(apanhaDeRelaxado, apanhaInteiro),
						  $"inteiro {apanhaInteiro:0.##########}, relaxado {apanhaRelaxado:0.##########}, de quem bate relaxado {apanhaDeRelaxado:0.##########}");

				double Encher(double barra, bool relax, bool knockback, bool quente, int tiques)
				{
					a.Ficha.powerMod = barra;
					a.Ficha.relaxado = relax;
					a.Knockback = knockback;
					a.ReservaDaLuta = 0;
					long agora = NowMs();
					a.TrocouEm = a.ReservaPagaEm = agora;   // na troca, com a reserva acabada de pagar
					a.GolpeNaTrocaEm = quente ? agora : agora - (long)(GainKnobs.SegundosDeLutaQuente * 1000) - 500;
					for (int i = 0; i < tiques; i++) CuidarDaReservaDaLuta(a);
					return a.ReservaDaLuta;
				}
				int cincoSegundos = (int)Math.Round(5 / SegundosPorFicha);
				double cheia = Encher(1, false, true, true, cincoSegundos), aMetade = Encher(0.5, false, true, true, cincoSegundos);
				AfirmarGn($"9e. **A RESERVA DA LUTA (o *\"bp invisivel\"*) ENCHE A CADA TIQUE DE TROCA QUENTE**: 5 s com o poder inteiro e o knockback "
						  + $"ligado guardam {5 * GainKnobs.ReservaPorSegundo:0.#} golpes de NPC -- e a 50% da barra, a metade (*\"menos bp no tick\"*)",
						  Perto(cheia, 5 * GainKnobs.ReservaPorSegundo) && Perto(aMetade, 2.5 * GainKnobs.ReservaPorSegundo),
						  $"cheia {cheia:0.###}, a 50% {aMetade:0.###}");
				double relaxada = Encher(1, true, true, true, cincoSegundos), semKnockback = Encher(1, false, false, true, cincoSegundos);
				AfirmarGn("9f. **RELAXADO OU COM O KNOCKBACK DESLIGADO, A RESERVA NAO ENCHE** (*\"enquanto o relaxed sem KB o bp por tick n aconteceria\"*)",
						  relaxada == 0 && semKnockback == 0, $"relaxado {relaxada:0.###}, sem knockback {semKnockback:0.###}");
				double fria = Encher(1, false, true, false, cincoSegundos);
				AfirmarGn($"9g. **COM A LUTA FRIA -- nenhum golpe entre os dois ha mais de {GainKnobs.SegundosDeLutaQuente:0} s -- A RESERVA NAO ENCHE** (dois "
						  + "jogadores trocando um soco a cada 9 s nao a encheriam)", fria == 0, $"{fria:0.###}");

				Encher(1, false, true, true, cincoSegundos);
				PrepararParaMedir(a, bp);
				a.TrocouEm = a.ReservaPagaEm + 1;   // uma troca nova
				CuidarDaReservaDaLuta(a);
				double pago = a.Ficha.BP - bp, esperado = (5 + SegundosPorFicha) * GainKnobs.ReservaPorSegundo * unidade;
				AfirmarGn("9h. **A TROCA SEGUINTE PAGA A RESERVA EM BP** (*\"ao trocarem golpe esse bp invisivel vira bp ganho no treino\"*): os 5 s guardados "
						  + "e o tique da troca, em golpes de NPC -- e ela zera",
						  Perto(pago, esperado) && a.ReservaDaLuta == 0, $"pago {pago:0.##########}, esperado {esperado:0.##########}, sobrou {a.ReservaDaLuta:0.###}");

				Encher(1, false, true, true, cincoSegundos);
				PorBp(a, bp);
				a.TrocouEm = NowMs() - JanelaDaTrocaMs - 500;   // a ultima troca saiu da janela
				CuidarDaReservaDaLuta(a);
				AfirmarGn($"9i. **SEM TROCA HA MAIS DE {GainKnobs.SegundosDaTroca:0} s, A RESERVA SE PERDE** (*\"esse bp invisivel por tick é descartado pq ninguém "
						  + "se bateu mais\"*): zera, e nao vira BP", a.ReservaDaLuta == 0 && a.Ficha.BP == bp, $"sobrou {a.ReservaDaLuta:0.###}, BP +{a.Ficha.BP - bp:0.##########}");

				double gravAntes = a.Ficha.gravmult, maestriaAntes = a.Ficha.GravMastered;
				try
				{
					a.Ficha.gravmult = 3 - a.Ficha.Planetgrav;   // 3x com a maestria em 1x: abaixo do "demais pra treinar" (4x a maestria)
					Encher(1, false, true, true, cincoSegundos);
					PrepararParaMedir(a, bp);
					a.Ficha.GravMastered = 1;
					a.TrocouEm = a.ReservaPagaEm + 1;
					CuidarDaReservaDaLuta(a);
					AfirmarGn("9j. A RESERVA PAGA SO O BP: a maestria de gravidade nao sobe com ela (ela nao e golpe; com ela a luta em gravidade acostumaria "
							  + "o corpo umas duas vezes mais depressa)", a.Ficha.BP > bp && a.Ficha.GravMastered == 1,
							  $"BP +{a.Ficha.BP - bp:0.##########}, maestria {a.Ficha.GravMastered:0.#######}");
				}
				finally { a.Ficha.gravmult = gravAntes; a.Ficha.GravMastered = maestriaAntes; }

				// ---- (2026-10-29, o pedido 162) contra o NPC a barra tambem conta, e o botao "Igualar ao alvo"
				SocoMedido NoNpc(double barra, bool relax)
				{
					a.Ficha.powerMod = barra;
					a.Ficha.relaxado = relax;
					return SocoEm(a, n);
				}
				SocoMedido npcCheio = NoNpc(1, false), npcPiso = NoNpc(0.01, false), npcRelaxado = NoNpc(1, true);
				AfirmarGn($"9k. (o pedido 162) **CONTRA O NPC A BARRA TAMBEM CONTA** (*\"abaixar o poder faz os seus ganhos de treino cairem linearmente\"*): o "
						  + $"soco com o poder inteiro rende o de sempre, e a 1% (ou relaxado) rende {GainKnobs.TrocaNoPiso:0.##}",
						  npcCheio.Acertou && npcPiso.Acertou && npcRelaxado.Acertou && Perto(npcCheio.Ganho, unidade)
						  && Perto(npcPiso.Ganho, unidade * GainKnobs.TrocaNoPiso) && Perto(npcRelaxado.Ganho, unidade * GainKnobs.TrocaNoPiso),
						  $"cheio {npcCheio.Ganho / unidade:0.###}, a 1% {npcPiso.Ganho / unidade:0.###}, relaxado {npcRelaxado.Ganho / unidade:0.###}");

				a.Ficha.powerMod = 1;
				a.Ficha.relaxado = false;
				a.Livro!.DarComoEnsinada(SkillKiControl);
				a.Niveis.Por(SkillKiControl, 5);
				ServerPlayer fraco = ForjarV2("Fraco", longe + new Vec2(0, 3 * T), bp / 4);
				ServerPlayer minusculo = ForjarV2("Minusculo", longe + new Vec2(0, 5 * T), bp / 1000);
				ServerPlayer forte = ForjarV2("Forte", longe + new Vec2(0, 7 * T), bp * 4);
				try
				{
					double Igualar(ServerPlayer alvoDoBotao, out List<string> disse)
					{
						a.Ficha.powerMod = 1;
						// o expresso de agora, pela conta do tique (o `PrepararParaMedir` o deixa em 1.000, e o botao anterior o baixou)
						RepercutirPoder(a);
						a.AlvoId = alvoDoBotao.Id;
						disse = Ouvir(() => IgualarAoAlvo(a));
						return a.Ficha.powerMod;
					}
					double aoFraco = Igualar(fraco, out List<string> disseFraco);
					double expressoIgual = a.Ficha.expressedBP / Math.Max(fraco.Ficha.expressedBP, 1e-9);
					double aoMinusculo = Igualar(minusculo, out List<string> disseMinusculo);
					double aoForte = Igualar(forte, out List<string> disseForte);
					AfirmarGn("9l. (o pedido 162) **O BOTAO \"IGUALAR AO ALVO\" BAIXA A BARRA ATE O PODER DELE**: contra quem tem 1/4 do seu poder, o expresso "
							  + "fica igual ao dele; contra quem expressa 1% ou menos, a barra vai ao piso (e o treino ali rende 1/4); e contra quem e mais forte, "
							  + "nada se mexe",
							  Math.Abs(expressoIgual - 1) < 0.05 && aoFraco < 0.5 && aoMinusculo == PoderEmUso.Piso && Disse(disseMinusculo, "1/4")
							  && aoForte == 1 && Disse(disseForte, "não é mais fraco"),
							  $"ao fraco {aoFraco:0.###} (expresso {expressoIgual:0.###}x o dele) | {Ultimos(disseFraco)}; ao minusculo {aoMinusculo:0.###}; "
							  + $"ao forte {aoForte:0.###} | {Ultimos(disseForte)}");
					b.AlvoId = fraco.Id;
					List<string> semControle = Ouvir(() => IgualarAoAlvo(b));
					AfirmarGn("9m. ...e quem nao sabe controlar o proprio poder (sem o Basic Ki Control 5) ouve por que, e a barra fica",
							  Disse(semControle, "não sabe controlar o próprio poder") && b.Ficha.powerMod == 1, Ultimos(semControle));
				}
				finally
				{
					a.AlvoId = b.AlvoId = 0;
					foreach (ServerPlayer x in new[] { fraco, minusculo, forte }) RemoverNpc(x);
				}
			}
			finally
			{
				foreach (ServerPlayer p in new[] { a, b })
				{
					p.Ficha.powerMod = 1;
					p.Ficha.relaxado = false;
					p.Knockback = true;
					p.ReservaDaLuta = 0;
					p.TrocouEm = p.ReservaPagaEm = p.GolpeNaTrocaEm = 0;
				}
			}

			// ---------------------------------------------------------------- 10. a reserva da luta contra NPC
			// O dono (2026-12-06, o pedido 296): *"e faça o pve tb ter aquilo do pvp q um bp invisivel vai acumulando e libera no soco, so q ele
			// sobe mais devagar etc ja q pve é pra dar menos poder q o pvp"*. O soco e o `Atacar` de producao e a reserva e o tique de producao
			// (`CuidarDaReservaDaLuta`, que chama a do PvE), com os relogios escritos a mao como na familia 9 (a bancada roda num quadro so).
			GD.Print("[ganho] -- 10) A RESERVA DA LUTA TAMBEM CONTRA NPC, MAIS DEVAGAR (dono, 2026-12-06) --");
			ServerPlayer? leaoDaBancada = null;
			void DescartarOLeao()
			{
				if (leaoDaBancada == null) return;
				_animais.Remove(leaoDaBancada.Id);
				if (_players.ContainsKey(leaoDaBancada.Id)) RemoverNpc(leaoDaBancada);
				leaoDaBancada = null;
			}
			try
			{
				double unidade = noNpcA.Ganho;   // o soco num NPC: a regua de todas as razoes desta familia
				bool Perto(double medido, double esperado) => esperado > 0 && Math.Abs(medido / esperado - 1) < 0.03;
				int cincoSegundos = (int)Math.Round(5 / SegundosPorFicha);
				double porSegundo = GainKnobs.ReservaPorSegundo * GainKnobs.ReservaNoPve;
				void ZerarAsReservas(ServerPlayer p)
				{
					p.ReservaDoPve = p.ReservaDaLuta = 0;
					p.TrocouComNpcEm = p.ReservaDoPvePagaEm = 0;
					p.TrocouEm = p.ReservaPagaEm = p.GolpeNaTrocaEm = 0;
				}
				void EsquecerONpc()
				{
					_ultimoAtaque.Remove((a.Id, n.Id));
					_ultimoAtaque.Remove((n.Id, a.Id));
				}
				a.Ficha.powerMod = 1;
				a.Ficha.relaxado = false;
				a.Knockback = true;

				// ---- o que marca a troca com o NPC, pelo golpe de producao
				ZerarAsReservas(a);
				EsquecerONpc();
				SocoMedido semRevide = SocoEm(a, n);
				AfirmarGn("10a. **BATER NUM NPC QUE NAO TE ATACOU NAO ABRE A TROCA DO PvE** (o corpo parado, o caido, o proprio companheiro): o soco acerta "
						  + "e rende o de sempre, e a troca NAO fica marcada -- sem ela a reserva nao enche nem se paga",
						  semRevide.Acertou && Perto(semRevide.Ganho, unidade) && a.TrocouComNpcEm == 0, $"{semRevide}; troca {a.TrocouComNpcEm}");

				ZerarAsReservas(a);
				_ultimoAtaque[(n.Id, a.Id)] = NowMs();   // o NPC o atacou ha um instante
				SocoMedido comRevide = SocoEm(a, n);
				AfirmarGn("10b. **O SOCO NUM NPC QUE TE ATACOU ABRE A TROCA DO PvE**: o soco de producao a marca em quem bateu",
						  comRevide.Acertou && a.TrocouComNpcEm > 0, $"{comRevide}; troca {a.TrocouComNpcEm}");

				ZerarAsReservas(a);
				EsquecerONpc();
				_ultimoAtaque[(a.Id, n.Id)] = NowMs();   // ele atacou o NPC ha um instante: se o golpe LEVADO marcasse a troca, marcaria agora
				(bool apanhou, double ganhoDeQuemApanhou) = GanhoDeQuemApanha(n, a, pista, bp);
				AfirmarGn("10c. **O GOLPE QUE O JOGADOR LEVA DO NPC NAO MARCA A TROCA** (apanhar parado nao enche a reserva: so o golpe dele): o golpe "
						  + "encosta, rende a quem apanhou como sempre, e a troca nao fica marcada",
						  apanhou && ganhoDeQuemApanhou > 0 && a.TrocouComNpcEm == 0,
						  $"encostou {apanhou}, ganho {ganhoDeQuemApanhou:0.##########}; troca {a.TrocouComNpcEm}");

				leaoDaBancada = NascerNpc("animal_leao", terra, longe + new Vec2(0, 9 * T), 296);
				if (leaoDaBancada is { } leao)
				{
					ZerarAsReservas(a);
					_ultimoAtaque[(leao.Id, a.Id)] = NowMs();   // o leao o atacou ha um instante
					SocoMedido noBicho = SocoEm(a, leao);
					AfirmarGn("10d. **BICHO NAO ABRE A TROCA DO PvE** (contra bicho nao ha bonus de luta, e a reserva e um): o soco de producao num leao que "
							  + "o atacou acerta e rende o do soco, e a troca nao fica marcada",
							  EhAnimal(leao) && noBicho.Acertou && noBicho.Ganho > 0 && a.TrocouComNpcEm == 0, $"{noBicho}; troca {a.TrocouComNpcEm}");
					_ultimoAtaque.Remove((leao.Id, a.Id));
					_ultimoAtaque.Remove((a.Id, leao.Id));
				}
				else AfirmarGn("10d. (montagem) o leao da bancada nasceu", false);
				DescartarOLeao();   // fora da pista: o soco acha o corpo mais perto

				// ---- a reserva enche: os tiques de producao, com os relogios a mao. `quente`: o golpe dele no NPC que revidou foi agora (ou ha
				// 3,5 s). `pvp`: 0 = sem outro jogador; 1 = numa troca QUENTE com outro jogador (a reserva do PvP enche); 2 = a troca com ele
				// viva, mas FRIA; 3 = um golpe de jogador quente, sem troca nenhuma com ele (nos dois ultimos a do PvP nao enche).
				double EncherOPve(double barra, bool relax, bool knockback, bool quente, int pvp = 0)
				{
					a.Ficha.powerMod = barra;
					a.Ficha.relaxado = relax;
					a.Knockback = knockback;
					ZerarAsReservas(a);
					long agora = NowMs(), frio = agora - (long)(GainKnobs.SegundosDeLutaQuente * 1000) - 500;
					a.TrocouComNpcEm = a.ReservaDoPvePagaEm = quente ? agora : frio;   // o golpe dele no NPC, com a reserva acabada de pagar
					if (pvp is 1 or 2) a.TrocouEm = a.ReservaPagaEm = agora;
					if (pvp != 0) a.GolpeNaTrocaEm = pvp == 2 ? frio : agora;
					for (int i = 0; i < cincoSegundos; i++) CuidarDaReservaDaLuta(a);
					return a.ReservaDoPve;
				}
				double cheia = EncherOPve(1, false, true, true), aMetade = EncherOPve(0.5, false, true, true);
				AfirmarGn($"10e. **A RESERVA DO PvE ENCHE MAIS DEVAGAR QUE A DO PvP** (*\"so q ele sobe mais devagar\"*): {cincoSegundos} tiques (5 s) de "
						  + $"luta quente com o poder inteiro e o knockback ligado guardam {5 * porSegundo:0.###} golpes de NPC ({GainKnobs.ReservaNoPve:0.##} "
						  + $"dos {5 * GainKnobs.ReservaPorSegundo:0.#} do PvP) -- e a 50% da barra, a metade disso",
						  Perto(cheia, 5 * porSegundo) && Perto(aMetade, 2.5 * porSegundo), $"cheia {cheia:0.###}, a 50% {aMetade:0.###}");
				GainKnobs.ReservaDoPveNoRitmoDoPvpDeTeste = true;
				try
				{
					double noRitmoDoPvp = EncherOPve(1, false, true, true);
					AfirmarGn("10f. (defeito injetado: a reserva do PvE no ritmo da do PvP) a mesma regua de 10e REPROVA: os tiques guardam o do PvP",
							  !Perto(noRitmoDoPvp, 5 * porSegundo) && Perto(noRitmoDoPvp, 5 * GainKnobs.ReservaPorSegundo), $"guardou {noRitmoDoPvp:0.###}");
				}
				finally { GainKnobs.ReservaDoPveNoRitmoDoPvpDeTeste = false; }

				double relaxada = EncherOPve(1, true, true, true), semKnockback = EncherOPve(1, false, false, true), fria = EncherOPve(1, false, true, false);
				AfirmarGn("10g. RELAXADO, COM O KNOCKBACK DESLIGADO OU COM A LUTA FRIA (o ultimo golpe dele num NPC que revidou foi ha mais de "
						  + $"{GainKnobs.SegundosDeLutaQuente:0} s), A RESERVA DO PvE NAO ENCHE -- as mesmas travas da do PvP",
						  relaxada == 0 && semKnockback == 0 && fria == 0,
						  $"relaxado {relaxada:0.###}, sem knockback {semKnockback:0.###}, fria {fria:0.###}");

				double comOPvpQuente = EncherOPve(1, false, true, true, pvp: 1), aDoPvp = a.ReservaDaLuta;
				AfirmarGn("10h. **NO TIQUE EM QUE A RESERVA DO PvP ENCHE, A DO PvE NAO ENCHE** (lutando com um jogador e um NPC ao mesmo tempo guarda-se uma "
						  + $"so, a maior): a do PvE fica em zero e a do PvP guarda os {5 * GainKnobs.ReservaPorSegundo:0.#} de sempre",
						  comOPvpQuente == 0 && Perto(aDoPvp, 5 * GainKnobs.ReservaPorSegundo), $"PvE {comOPvpQuente:0.###}, PvP {aDoPvp:0.###}");
				double comATrocaFria = EncherOPve(1, false, true, true, pvp: 2), aDoPvpFria = a.ReservaDaLuta;
				double comGolpeSemTroca = EncherOPve(1, false, true, true, pvp: 3), aDoPvpSemTroca = a.ReservaDaLuta;
				AfirmarGn("10i. ...E SO NESSE TIQUE: com a troca entre jogadores viva mas FRIA, ou com um golpe de jogador quente SEM troca nenhuma (nos dois "
						  + "a do PvP nao enche), a do PvE enche o dela",
						  Perto(comATrocaFria, 5 * porSegundo) && aDoPvpFria == 0 && Perto(comGolpeSemTroca, 5 * porSegundo) && aDoPvpSemTroca == 0,
						  $"troca fria: PvE {comATrocaFria:0.###}, PvP {aDoPvpFria:0.###}; golpe sem troca: PvE {comGolpeSemTroca:0.###}, PvP {aDoPvpSemTroca:0.###}");

				// ---- o soco seguinte paga: os 5 s guardados, o SOCO DE PRODUCAO num NPC que revidou, o tique seguinte e o de depois
				(SocoMedido Soco, bool Marcou, double Pago, double Sobrou, double PagoDepois, double GuardouDepois) OSocoSeguinte()
				{
					EncherOPve(1, false, true, true);
					a.ReservaDoPvePagaEm -= 1000;                 // paga ha 1 s, na ultima troca: o carimbo do soco, deste milissegundo, e MAIS NOVO
					a.TrocouComNpcEm = a.ReservaDoPvePagaEm;
					EsquecerONpc();
					_ultimoAtaque[(n.Id, a.Id)] = NowMs();        // o NPC o atacou ha um instante
					SocoMedido oSoco = SocoEm(a, n);
					bool trocou = a.TrocouComNpcEm > a.ReservaDoPvePagaEm;
					PrepararParaMedir(a, bp);                     // o BP e o folego de volta ao ponto de partida da regua; a reserva e os relogios ficam
					CuidarDaReservaDaLuta(a);                     // o tique seguinte ao soco
					double pagou = a.Ficha.BP - bp, ficou = a.ReservaDoPve;
					CuidarDaReservaDaLuta(a);                     // ...e o de depois
					return (oSoco, trocou, pagou, ficou, a.Ficha.BP - bp - pagou, a.ReservaDoPve);
				}
				double esperado = (5 + SegundosPorFicha) * porSegundo * unidade;
				var seguinte = OSocoSeguinte();
				AfirmarGn("10j. **O SOCO SEGUINTE NUM NPC QUE REVIDOU PAGA A RESERVA EM BP** (*\"libera no soco\"*): o soco de producao marca a troca e o tique "
						  + "seguinte paga os 5 s guardados e o tique dele, em golpes de NPC -- e ela zera",
						  seguinte.Soco.Acertou && seguinte.Marcou && Perto(seguinte.Pago, esperado) && seguinte.Sobrou == 0,
						  $"{seguinte.Soco}; marcou {seguinte.Marcou}; pago {seguinte.Pago:0.##########}, esperado {esperado:0.##########}, "
						  + $"sobrou {seguinte.Sobrou:0.###}");
				AfirmarGn("10k. ...E CADA TROCA PAGA UMA VEZ SO: no tique de depois nada mais e pago, e a reserva volta a encher do zero",
						  seguinte.PagoDepois == 0 && Perto(seguinte.GuardouDepois, porSegundo * SegundosPorFicha),
						  $"pago depois {seguinte.PagoDepois:0.##########}, guardou {seguinte.GuardouDepois:0.###}");
				GainKnobs.PveSemReservaDeTeste = true;
				try
				{
					var deAntes = OSocoSeguinte();
					AfirmarGn("10l. (defeito injetado: a luta contra NPC sem reserva, o jogo de antes do pedido 296) a mesma regua de 10j REPROVA: o soco "
							  + "acerta e o tique seguinte nao paga nada", deAntes.Soco.Acertou && deAntes.Pago == 0 && !Perto(deAntes.Pago, esperado),
							  $"{deAntes.Soco}; pago {deAntes.Pago:0.##########}, a regua quer {esperado:0.##########}");
				}
				finally { GainKnobs.PveSemReservaDeTeste = false; }

				EncherOPve(1, false, true, true);
				double guardada = a.ReservaDoPve;
				PorBp(a, bp);
				a.TrocouComNpcEm = NowMs() - JanelaDaTrocaMs - 500;   // o ultimo golpe dele num NPC que revidou saiu da janela
				CuidarDaReservaDaLuta(a);
				AfirmarGn($"10m. **SEM GOLPE DO JOGADOR NUM NPC QUE REVIDOU HA MAIS DE {GainKnobs.SegundosDaTroca:0} s, A RESERVA DO PvE SE PERDE**: zera, e nao "
						  + "vira BP", guardada > 0 && a.ReservaDoPve == 0 && a.Ficha.BP == bp,
						  $"tinha {guardada:0.###}, sobrou {a.ReservaDoPve:0.###}, BP +{a.Ficha.BP - bp:0.##########}");

				double gravAntes = a.Ficha.gravmult, maestriaAntes = a.Ficha.GravMastered;
				try
				{
					a.Ficha.gravmult = 3 - a.Ficha.Planetgrav;   // 3x com a maestria em 1x: abaixo do "demais pra treinar" (4x a maestria)
					EncherOPve(1, false, true, true);
					PrepararParaMedir(a, bp);
					a.Ficha.GravMastered = 1;
					a.TrocouComNpcEm = a.ReservaDoPvePagaEm + 1;   // uma troca nova
					CuidarDaReservaDaLuta(a);
					AfirmarGn("10n. A RESERVA DO PvE PAGA SO O BP: a maestria de gravidade nao sobe com ela (ela nao e golpe), como a do PvP",
							  a.Ficha.BP > bp && a.Ficha.GravMastered == 1, $"BP +{a.Ficha.BP - bp:0.##########}, maestria {a.Ficha.GravMastered:0.#######}");
				}
				finally { a.Ficha.gravmult = gravAntes; a.Ficha.GravMastered = maestriaAntes; }
			}
			finally
			{
				GainKnobs.PveSemReservaDeTeste = GainKnobs.ReservaDoPveNoRitmoDoPvpDeTeste = false;
				DescartarOLeao();
				_ultimoAtaque.Remove((a.Id, n.Id));
				_ultimoAtaque.Remove((n.Id, a.Id));
				foreach (ServerPlayer p in new[] { a, b })
				{
					p.Ficha.powerMod = 1;
					p.Ficha.relaxado = false;
					p.Knockback = true;
					p.ReservaDoPve = p.ReservaDaLuta = 0;
					p.TrocouComNpcEm = p.ReservaDoPvePagaEm = 0;
					p.TrocouEm = p.ReservaPagaEm = p.GolpeNaTrocaEm = 0;
				}
			}

			// ---------------------------------------------------------------- 11. o corte da saga
			// (2026-12-06, o pedido 300) O dono: *"vamos colocar esse corte pre ssj linkado a saga do server, entao no inicio pre saga freeza todos
			// vao ter o corte q comentei, apos derrotar vegeta na terra, os ganhos voltam ao normal sem corte, adicione a opcao do adm pode mudar tb
			// o valor do corte (vai ter como ele escolher a % dos ganhos ate derrota de vegeta, o padrao sendo 1%)"*. Era o corte de antes do nivel
			// do SSJ1 de cada personagem (o pedido 297). Num processo de bancada ele nasce desligado -- as familias de cima medem o ganho inteiro --,
			// e esta liga o botao (`CorteDaSagaNaBancadaDeTeste`), monta as sagas na mao (o `sagas.json` do desenvolvedor nao conta) e devolve tudo
			// no fim: o estado das sagas (o da memoria e o do disco), a porcentagem e o botao.
			GD.Print("[ganho] -- 11) ATE A DERROTA DO VEGETA NA TERRA TODO CORPO GANHA A PORCENTAGEM DO ADMIN, PADRAO 1% (dono, 2026-12-06) --");
			{
				Fighter cdF = a.Ficha;
				string cdRacaDoA = a.Race;
				double cdAbsorb = cdF.AbsorbBP;
				double cdMarcoDoA = cdF.bp_milestone_mult, cdMarcoDoN = n.Ficha.bp_milestone_mult;
				HashSet<string> cdMarcosDoA = cdF.bp_milestones_done, cdMarcosDoN = n.Ficha.bp_milestones_done;
				Jandirus.Core.Npc.EstadoDasSagas cdSagas = _sagas;
				Jandirus.Core.Npc.EloDaSaga[] cdCadeia = _cadeia;
				Jandirus.Core.Npc.VilaoGuardado? cdVilao = _vilaoPorRetomar;
				bool cdPorRetomar = _sagasPorRetomar;
				double cdPorcento = CorteDaSaga.Porcento;
				// os ids escritos aqui, e nao as constantes do Core (`Sagas.EloDoVegeta`, `Sagas.MoldeDoVegeta`): o mutante delas tem de cair
				const string cdElo = "saiyajins", cdMolde = "vegeta_saiyajin";
				int cdIndice = Array.FindIndex(cdCadeia, cdUm => cdUm.Id == cdElo);
				Jandirus.Core.Npc.MoldeDeNpc? cdFichaDoVegeta = _moldes?.Get(cdMolde);
				bool cdMontou = cdIndice >= 2 && cdIndice + 1 < cdCadeia.Length && cdFichaDoVegeta != null
					&& Array.Exists(cdCadeia[cdIndice].Chefes, cdChefeDoElo => cdChefeDoElo.Molde == cdMolde)
					&& cdCadeia[cdIndice - 2].Id == "freeza_vegeta" && cdCadeia[cdIndice - 1].Id == "raditz";
				AfirmarGn("(montagem) a cadeia de sagas tem o Freeza no Vegeta, o Raditz e o elo de Nappa e Vegeta (com o Vegeta), e um elo depois dele",
						  cdMontou, string.Join(" -> ", cdCadeia.Select(cdOutro => cdOutro.Id)));
				if (!cdMontou) return;

				// QUANTO A SAGA CORTA DESTE CORPO AGORA: a base de ganho dele (`BpGainBase`) sobre a mesma conta sem o fator
				static double CdRazao(Fighter cdQuem) =>
					cdQuem.BpGainBase() / (GainKnobs.LinearGainBase * Math.Max(cdQuem.BPMod, 0.1) * cdQuem.bp_milestone_mult);
				static bool CdUmPorCento(double cdX) => Math.Abs(cdX - 0.01) < 1e-12;
				static bool CdInteira(double cdY) => Math.Abs(cdY - 1) < 1e-12;
				static void CdSemMarco(Fighter cdQuemZera)
				{
					cdQuemZera.bp_milestone_mult = 1;
					cdQuemZera.bp_milestones_done = new HashSet<string>(StringComparer.Ordinal);
				}
				// ANTES DO VEGETA: a cadeia do zero com o Freeza no Vegeta e o Raditz vencidos, e o elo de Nappa e Vegeta contando os dias. O marco
				// de todo elo fica anotado, pra ninguem o bater no meio da medida (o registro grava as sagas, e acertaria o corte por conta propria)
				void CdAntes()
				{
					Zerar();
					foreach (Jandirus.Core.Npc.EstadoDoElo cdCada in _sagas.Elos) cdCada.MarcoBatidoPor = "bancada";
					foreach (string cdJa in new[] { "freeza_vegeta", "raditz", cdElo }) Elo(cdJa).Disparou = true;
					Elo("freeza_vegeta").Fase = Elo("raditz").Fase = Jandirus.Core.Npc.FaseDaSaga.Vencida;
					Elo(cdElo).Fase = Jandirus.Core.Npc.FaseDaSaga.Contando;
					AtualizarOCorteDaSaga();
				}
				// O ELO DE NAPPA E VEGETA NESTA FASE (o resto como no "antes"), e o corte acertado
				void CdComOElo(Jandirus.Core.Npc.FaseDaSaga cdFaseDoElo)
				{
					CdAntes();
					Elo(cdElo).Fase = cdFaseDoElo;
					AtualizarOCorteDaSaga();
				}
				// DEPOIS DO VEGETA: o elo de Nappa e Vegeta vencido
				void CdDepois() => CdComOElo(Jandirus.Core.Npc.FaseDaSaga.Vencida);
				try
				{
					CorteDaSagaNaBancadaDeTeste = true;
					CorteDaSaga.Mudar(CorteDaSaga.PorcentoPadrao);
					PorBp(a, bp);
					PorBp(n, bp);

					// ---- 11a: antes do Vegeta, todo corpo
					CdAntes();
					CdSemMarco(cdF);
					a.Race = "Saiyan";
					double cdSaiyajin = CdRazao(cdF);
					// (2026-12-16, o pedido 409) O Majin do ensaio de estresse chegou antes da queda do Vegeta.
					const double porta409 = Jandirus.Core.Forms.Catalogo.PortaSsj1;
					var novo409 = new Fighter { Race = "Majin", Class = "Corrupted Majin", BP = porta409 - 5, relBPmax = 1e8 };
					novo409.IniciarRitmoDeTreino(nascimento: true);
					novo409.ContarTreino(5.24 * 3600);
					novo409.BP += novo409.GanhoDeAtividade(7);
					double primeira409 = novo409.BP;
					double limitado409 = novo409.GanhoDeAtividade(7);
					novo409.ContarTreino(24 * 3600 - 5.24 * 3600);
					double livre409 = novo409.GanhoDeAtividade(7);
					AfirmarGn("BP409.1. o treino antes do Vegeta tambem espera 24 h e mantem o percentual da saga",
						CorteDaSaga.Ligado && primeira409 == porta409 - 1 && limitado409 == 0 && livre409 == 7 && CorteDaSaga.Fator == 0.01,
						$"{primeira409}, {limitado409}, {livre409}");
					var z409 = new Fighter { Race = "Saiyan", Class = "Normal", BP = porta409 - 1, relBPmax = 1e8, zenkaiGuardado = 100 };
					z409.IniciarRitmoDeTreino(nascimento: true);
					double extra409 = z409.SoltarOZenkai(false, false, Jandirus.Core.Forms.Catalogo.PortaSsj3);
					z409.ContarTreino(0.2);
					AfirmarGn("BP409.2. Zenkai pode cruzar sem horas e a nova etapa comeca do zero",
						extra409 > 1 && z409.BP > porta409 && z409.etapaDeTreino == 1 && z409.segundosDeTreino == 0.2, $"{extra409}, {z409.BP}");
					a.Race = "Human";
					double cdHumano = CdRazao(cdF);
					CdSemMarco(n.Ficha);
					double cdNpc = CdRazao(n.Ficha);
					double cdMarcoSsj = cdF.ReachMilestone(Milestones.Ssj);
					double cdSsj = CdRazao(cdF);
					AfirmarGn("11a. **ANTES DA DERROTA DO VEGETA TODO CORPO GANHA 1%** (o padrao do dono): a base de todo ganho de poder (`BpGainBase`) do "
							  + "jogador Saiyajin, do Humano, do NPC e de quem ja e Super Saiyajin (o marco x2) e um centesimo da conta sem o corte",
							  CorteDaSaga.Ligado && CorteDaSaga.Porcento == 1 && CdUmPorCento(cdSaiyajin) && CdUmPorCento(cdHumano) && CdUmPorCento(cdNpc)
							  && cdMarcoSsj == 2 && CdUmPorCento(cdSsj),
							  $"Saiyajin x{cdSaiyajin:0.####}, Humano x{cdHumano:0.####}, NPC x{cdNpc:0.####}, "
							  + $"Super Saiyajin (marco x{cdMarcoSsj:0.##}) x{cdSsj:0.####}");

					// ---- 11b a 11d: o que o corte faz no treino, no soco e na succao de verdade
					CdSemMarco(cdF);
					CdDepois();
					// (2026-12-16, o pedido 407) Isolar o corte em 11b e 11c, conferindo tambem o valor pago no perfil real.
					var corpo407 = (cdF.Race, cdF.Class);
					(cdF.Race, cdF.Class) = ("Human", "Normal");
					const double humano407 = 0.16535337690175056 * 0.51;
					var cdMinutoDepois = UmMinuto(1, 1);
					SocoMedido cdSocoDepois = SocoEm(a, n);
					TestarRitmoDeTreino407(b, n);
					CdAntes();
					var cdMinutoAntes = UmMinuto(1, 1);
					SocoMedido cdSocoAntes = SocoEm(a, n);
					(cdF.Race, cdF.Class) = corpo407;
					AfirmarGn("BP407.1. treino e luta usam o perfil humano da primeira etapa so depois do Vegeta",
						Bate(Vezes(cdMinutoDepois.Bp, cdMinutoAntes.Bp), humano407 * 100) && Bate(Vezes(cdSocoDepois.Ganho, cdSocoAntes.Ganho), humano407 * 100)
						&& !CorteDaSaga.DepoisDeVegeta, $"minuto {cdMinutoDepois.Bp} / {cdMinutoAntes.Bp}, soco {cdSocoDepois.Ganho} / {cdSocoAntes.Ganho}");
					cdMinutoDepois = (cdMinutoDepois.Bp / humano407, cdMinutoDepois.Painel, cdMinutoDepois.Banco / humano407);
					cdSocoDepois = cdSocoDepois with { Ganho = cdSocoDepois.Ganho / humano407 };
					double cdRazaoDoMinuto = Vezes(cdMinutoDepois.Bp + cdMinutoDepois.Banco, cdMinutoAntes.Bp + cdMinutoAntes.Banco);
					AfirmarGn("11b. **UM MINUTO DE TREINO DE PRODUCAO RENDE 100x MENOS ANTES DO VEGETA**: o BP e o que o banco do potencial guardou, juntos",
							  cdMinutoAntes.Bp > 0 && Bate(cdRazaoDoMinuto, 100) && Bate(Vezes(cdMinutoDepois.Bp, cdMinutoAntes.Bp), 100),
							  $"depois {cdMinutoDepois.Bp:0.######} BP/min, antes {cdMinutoAntes.Bp:0.########} | {cdRazaoDoMinuto:0.###}x");
					AfirmarGn("11c. **O SOCO NUM NPC TAMBEM**: o mesmo golpe rende 100x menos antes do Vegeta",
							  cdSocoAntes.Saiu && cdSocoAntes.Acertou && cdSocoAntes.Ganho > 0 && Bate(Vezes(cdSocoDepois.Ganho, cdSocoAntes.Ganho), 100),
							  $"depois: {cdSocoDepois} | antes: {cdSocoAntes}");

					// A SUCCAO DE VIDA, pelo metodo de producao: o NPC nocauteado ao lado, a recarga de cinco minutos fora da conta
					double CdSuccao()
					{
						PrepararParaMedir(a, bp);
						cdF.AbsorbBP = 0;
						_prontoSuccaoG4.Remove(a.Id);
						Estacionar(b);
						a.Pos = pista;
						Encostar(a, n, tiles: 0.6);
						SugarVidaG4(a);
						return cdF.BP - bp;
					}
					n.Ficha.KO = true;
					CdDepois();
					// (2026-12-15, o pedido 401) A mesma succao da prova 11d, partindo de tecnologia fracionaria.
					var tech401 = (cdF.techskill, cdF.techXp, n.Ficha.techskill);
					cdF.techskill = 99.5;
					cdF.techXp = 77;
					n.Ficha.techskill = 100;
					double cdSuccaoDepois = CdSuccao();
					AfirmarGn("T401.5. a succao de tecnologia respeita 100 e zera o XP ao chegar la",
						cdF.techskill == 100 && cdF.techXp == 0 && n.Ficha.techskill == 100, $"nivel {cdF.techskill}, xp {cdF.techXp}");
					(cdF.techskill, cdF.techXp, n.Ficha.techskill) = tech401;
					CdAntes();
					double cdSuccaoAntes = CdSuccao();
					n.Ficha.KO = false;
					AfirmarGn("11d. **A SUCCAO DE VIDA (`Life Suck`) TAMBEM RENDE 1% ANTES DO VEGETA**: ela soma direto no BP, por fora da base de ganho, e "
							  + "o mesmo nocauteado paga um centesimo",
							  cdSuccaoDepois > 0 && Math.Abs(cdSuccaoAntes / cdSuccaoDepois - 0.01) < 1e-6,
							  $"depois +{cdSuccaoDepois:0.###} BP, antes +{cdSuccaoAntes:0.#####}");

					// ---- 11e: o Vegeta cai pelo funil de producao, e o corte sai no mesmo tique
					CdSemMarco(cdF);
					CdComOElo(Jandirus.Core.Npc.FaseDaSaga.EmCurso);
					Jandirus.Core.Npc.EstadoDoElo cdS = Elo(cdElo);
					var cdEv = new Jandirus.Core.Npc.EstadoDoChefe { Molde = cdMolde, Bps = Jandirus.Core.Npc.Sagas.Pinar(cdFichaDoVegeta!, 0) };
					cdS.Chefes.Add(cdEv);
					NascerChefeDaSaga(cdCadeia[cdIndice], cdS, cdEv, ComoChegou.Retomando);
					ServerPlayer? cdVegeta = Corpo(cdEv);
					bool cdCortadoComEleDePe = CorteDaSaga.Ligado && CdUmPorCento(CdRazao(cdF));
					if (cdVegeta != null) DerrubarSy(cdVegeta, a);
					double cdDepoisDaQueda = CdRazao(cdF);
					AfirmarGn("11e. **O VEGETA DERROTADO NA TERRA DEVOLVE O GANHO INTEIRO NA HORA**: com ele de pe o corte vale; ele cai pelo funil de "
							  + "producao (o golpe que mata, a derrota, o tique das sagas) e, nesse mesmo tique, a base volta inteira",
							  cdVegeta != null && cdCortadoComEleDePe && cdEv.Fase == Jandirus.Core.Npc.FaseDoChefe.Derrotado && !CorteDaSaga.Ligado
							  && CdInteira(cdDepoisDaQueda),
							  $"Vegeta nasceu {cdVegeta != null}, de pe cortado {cdCortadoComEleDePe}; depois: {cdEv.Fase}, elo {cdS.Fase}, "
							  + $"base x{cdDepoisDaQueda:0.####}");
					foreach (ServerPlayer cdCaido in ChefesNoMundo()) RemoverNpc(cdCaido);

					// ---- 11f a 11j: o que conta como "passou do Vegeta" (`Sagas.PassouDoVegeta`)
					var cdFases = new List<string>();
					bool cdTerminadoTira = true, cdAndandoCorta = true;
					foreach (Jandirus.Core.Npc.FaseDaSaga cdFase in Enum.GetValues<Jandirus.Core.Npc.FaseDaSaga>())
					{
						if (cdFase == Jandirus.Core.Npc.FaseDaSaga.Adormecida) continue;
						CdComOElo(cdFase);
						bool cdTerminou = Jandirus.Core.Npc.Sagas.Terminou(cdFase);
						if (cdTerminou) cdTerminadoTira &= !CorteDaSaga.Ligado && CdInteira(CdRazao(cdF));
						else cdAndandoCorta &= CorteDaSaga.Ligado && CdUmPorCento(CdRazao(cdF));
						cdFases.Add($"{cdFase}: {(CorteDaSaga.Ligado ? "corte" : "inteiro")}");
					}
					AfirmarGn("11f. **O ELO DE NAPPA E VEGETA TERMINADO TIRA O CORTE, NAS TRES FASES** (vencido, consumado, cancelado -- `Sagas.Terminou`); "
							  + "contando os dias e em curso, o corte fica",
							  cdTerminadoTira && cdAndandoCorta && cdFases.Count == 5, string.Join("; ", cdFases));

					CdComOElo(Jandirus.Core.Npc.FaseDaSaga.EmCurso);
					var cdNappa = new Jandirus.Core.Npc.EstadoDoChefe { Molde = "nappa", Fase = Jandirus.Core.Npc.FaseDoChefe.NoMundo };
					var cdOVegeta = new Jandirus.Core.Npc.EstadoDoChefe { Molde = cdMolde, Fase = Jandirus.Core.Npc.FaseDoChefe.NoMundo };
					Elo(cdElo).Chefes.AddRange(new[] { cdNappa, cdOVegeta });
					AtualizarOCorteDaSaga();
					bool cdDePeCorta = CorteDaSaga.Ligado;
					cdNappa.Fase = Jandirus.Core.Npc.FaseDoChefe.Derrotado;
					AtualizarOCorteDaSaga();
					bool cdSoONappaCorta = CorteDaSaga.Ligado;
					cdNappa.Fase = Jandirus.Core.Npc.FaseDoChefe.NoMundo;
					cdOVegeta.Fase = Jandirus.Core.Npc.FaseDoChefe.Derrotado;
					AtualizarOCorteDaSaga();
					bool cdVegetaCaidoTira = !CorteDaSaga.Ligado && CdInteira(CdRazao(cdF));
					AfirmarGn("11g. **O VEGETA DERROTADO COM O ELO AINDA EM CURSO TIRA O CORTE** (o Nappa de pe: a queda dele, sem esperar o elo fechar): "
							  + "com os dois de pe o corte fica, com so o Nappa caido tambem",
							  cdDePeCorta && cdSoONappaCorta && cdVegetaCaidoTira,
							  $"de pe: corte {cdDePeCorta}; so o Nappa caido: corte {cdSoONappaCorta}; o Vegeta caido: corte {!cdVegetaCaidoTira}");

					cdOVegeta.Fase = Jandirus.Core.Npc.FaseDoChefe.Consumido;
					AtualizarOCorteDaSaga();
					bool cdConsumidoTira = !CorteDaSaga.Ligado;
					cdOVegeta.Fase = Jandirus.Core.Npc.FaseDoChefe.ACaminho;
					AtualizarOCorteDaSaga();
					bool cdACaminhoCorta = CorteDaSaga.Ligado;
					AfirmarGn("11h. **O VEGETA CONSUMIDO (absorvido, ou o evento acabou por cima dele) TAMBEM TIRA O CORTE**; a caminho, nao",
							  cdConsumidoTira && cdACaminhoCorta, $"consumido: corte {!cdConsumidoTira}; a caminho: corte {cdACaminhoCorta}");

					string cdDepoisDoElo = cdCadeia[cdIndice + 1].Id;
					CdAntes();
					bool cdOsDeAntesCortam = CorteDaSaga.Ligado;
					Elo(cdDepoisDoElo).Disparou = true;
					AtualizarOCorteDaSaga();
					bool cdPosteriorTira = !CorteDaSaga.Ligado && CdInteira(CdRazao(cdF));
					AfirmarGn($"11i. **UM ELO DEPOIS DO DE NAPPA E VEGETA JA DISPARADO TIRA O CORTE** (o save de antes do pedido 210, ou o admin que resetou "
							  + $"so a saga Saiyajin num servidor adiantado): o elo `{cdElo}` contando os dias e o `{cdDepoisDoElo}` disparado, sem corte "
							  + "-- e o Freeza e o Raditz disparados (os elos de ANTES) nao tiram",
							  cdOsDeAntesCortam && cdPosteriorTira, $"so os de antes: corte {cdOsDeAntesCortam}; com o de depois: corte {!cdPosteriorTira}");

					var cdNada = new Jandirus.Core.Npc.EstadoDasSagas();
					Jandirus.Core.Npc.EloDaSaga[] cdSemOElo = [.. cdCadeia.Where(cdSobra => cdSobra.Id != cdElo)];
					bool cdVaziaPassou = Jandirus.Core.Npc.Sagas.PassouDoVegeta([], cdNada);
					bool cdSemOEloPassou = Jandirus.Core.Npc.Sagas.PassouDoVegeta(cdSemOElo, cdNada);
					bool cdInteiraNaoPassou = !Jandirus.Core.Npc.Sagas.PassouDoVegeta(cdCadeia, cdNada);
					AfirmarGn("11j. **SEM O ELO DE NAPPA E VEGETA NA CADEIA NAO HA CORTE** (nao ha Vegeta pra derrotar): com o estado das sagas novo, a cadeia "
							  + "vazia e a cadeia sem o elo ja passaram do Vegeta, e a cadeia inteira nao",
							  cdVaziaPassou && cdSemOEloPassou && cdInteiraNaoPassou && cdSemOElo.Length == cdCadeia.Length - 1,
							  $"vazia {cdVaziaPassou}, sem o elo {cdSemOEloPassou}, inteira {!cdInteiraNaoPassou}");

					// ---- 11k a 11n: quem acerta o corte quando o estado das sagas muda (a carga, o tique, a limpeza; a gravacao e a 11e)
					CdDepois();
					SalvarSagas();
					CorteDaSaga.Ligado = true;   // o valor de antes da carga
					CarregarSagas();
					bool cdCargaDepois = !CorteDaSaga.Ligado;
					CdAntes();
					SalvarSagas();
					CorteDaSaga.Ligado = false;
					CarregarSagas();
					bool cdCargaAntes = CorteDaSaga.Ligado;
					_sagasPorRetomar = false;
					_vilaoPorRetomar = cdVilao;
					AfirmarGn("11k. **A CARGA DAS SAGAS (`CarregarSagas`) ACERTA O CORTE PELO ESTADO LIDO**: o gravado depois do Vegeta o desliga, o gravado "
							  + "antes o liga -- seja qual for o valor que ele tinha",
							  cdCargaDepois && cdCargaAntes, $"depois do Vegeta: corte {!cdCargaDepois}; antes: corte {cdCargaAntes}");

					CdAntes();
					bool cdCortadoComACadeia = CorteDaSaga.Ligado;
					_moldes!.Cadeia = [];
					CarregarSagas();
					bool cdCargaVazia = !CorteDaSaga.Ligado;
					CorteDaSaga.Ligado = true;
					TickDasSagas();
					bool cdTiqueVazio = !CorteDaSaga.Ligado;
					_moldes.Cadeia = cdCadeia;
					_cadeia = cdCadeia;
					_sagasPorRetomar = false;
					_vilaoPorRetomar = cdVilao;
					AfirmarGn("11l. **SEM CADEIA DE SAGAS NO `npcs.json` NAO HA CORTE**, na carga e no tique (as duas voltas da cadeia vazia)",
							  cdCortadoComACadeia && cdCargaVazia && cdTiqueVazio,
							  $"com a cadeia: corte {cdCortadoComACadeia}; vazia, na carga: corte {!cdCargaVazia}; no tique: corte {!cdTiqueVazio}");

					CdAntes();
					Elo(cdDepoisDoElo).Disparou = true;   // trocado na mao, sem gravar: o `_sagas = guardado` das bancadas e dos palcos de robo
					bool cdCortadoAntesDoTique = CorteDaSaga.Ligado;
					TickDasSagas();
					AfirmarGn("11m. **O TIQUE DAS SAGAS (`TickDasSagas`) ACERTA O CORTE DE QUEM TROCA O ESTADO SEM GRAVAR**: o elo depois do de Nappa e "
							  + "Vegeta disparado na mao deixa o corte ligado ate o tique, e o tique o desliga",
							  cdCortadoAntesDoTique && !CorteDaSaga.Ligado, $"antes do tique: corte {cdCortadoAntesDoTique}; depois: {CorteDaSaga.Ligado}");

					CdDepois();
					bool cdLivreAntesDaLimpeza = !CorteDaSaga.Ligado;
					ZerarSagas();
					_sagasPorRetomar = false;
					AfirmarGn("11n. **A LIMPEZA TOTAL DAS SAGAS (`ZerarSagas`, a do `admin_limpar`) DEVOLVE O CORTE NA HORA**: o servidor que tinha passado do "
							  + "Vegeta volta ao comeco da cadeia, e o corte volta junto",
							  cdLivreAntesDaLimpeza && CorteDaSaga.Ligado && CdUmPorCento(CdRazao(cdF)),
							  $"antes da limpeza: corte {!cdLivreAntesDaLimpeza}; depois: corte {CorteDaSaga.Ligado}, base x{CdRazao(cdF):0.####}");

					// ---- 11o, 11p: a porcentagem do admin (`CorteDaSaga.Mudar`)
					CdSemMarco(cdF);
					CdAntes();
					bool cdMudouPraDez = CorteDaSaga.Mudar(10);
					double cdComDez = CdRazao(cdF);
					bool cdMudouPraCem = CorteDaSaga.Mudar(100);
					double cdComCem = CdRazao(cdF);
					AfirmarGn("11o. **A PORCENTAGEM DO ADMIN E O GANHO ATE O VEGETA**: 10% = a base 10x menor, 100% = a base inteira, com o corte ligado",
							  cdMudouPraDez && cdMudouPraCem && CorteDaSaga.Ligado && Math.Abs(cdComDez - 0.1) < 1e-12 && CdInteira(cdComCem),
							  $"10%: x{cdComDez:0.####}; 100%: x{cdComCem:0.####}");

					CorteDaSaga.Mudar(10);
					var cdAceitos = new List<string>();
					foreach (double cdFora in new[] { 0, 0.001, 100.5, -5, double.NaN, double.PositiveInfinity })
						if (CorteDaSaga.Mudar(cdFora) || CorteDaSaga.Porcento != 10) cdAceitos.Add($"{cdFora}: ficou {CorteDaSaga.Porcento}%");
					double cdDepoisDasRecusas = CdRazao(cdF);
					bool cdBordas = CorteDaSaga.Mudar(CorteDaSaga.PorcentoMinimo) && CorteDaSaga.Porcento == 0.01
									&& CorteDaSaga.Mudar(CorteDaSaga.PorcentoMaximo) && CorteDaSaga.Porcento == 100;
					AfirmarGn("11p. **A PORCENTAGEM FORA DE 0,01 A 100 E RECUSADA SEM MEXER EM NADA**: 0, 0,001, 100,5, -5, NaN e infinito nao entram e o "
							  + "ganho segue nos 10% -- e as duas bordas entram",
							  cdAceitos.Count == 0 && Math.Abs(cdDepoisDasRecusas - 0.1) < 1e-12 && cdBordas,
							  $"aceitos: {string.Join(", ", cdAceitos)}; base x{cdDepoisDasRecusas:0.####}; bordas {cdBordas}");
					CorteDaSaga.Mudar(CorteDaSaga.PorcentoPadrao);

					// ---- 11p2: o numero guardado e o que o admin le (a revisao do pedido 300)
					bool cdEntrouComCasas = CorteDaSaga.Mudar(0.123456);
					double cdGuardado = CorteDaSaga.Porcento;
					bool cdBordaDeBaixo = CorteDaSaga.Mudar(0.010004) && CorteDaSaga.Porcento == CorteDaSaga.PorcentoMinimo;
					AfirmarGn("11p2. **A PORCENTAGEM E GUARDADA COM AS 4 CASAS QUE O ADMIN LE**: 0,123456 entra como 0,1235 (o que a aba e o chat "
							  + "escrevem), e 0,010004 como 0,01",
							  cdEntrouComCasas && Math.Abs(cdGuardado - 0.1235) < 1e-12 && cdBordaDeBaixo,
							  $"0,123456 -> {cdGuardado.ToString(System.Globalization.CultureInfo.InvariantCulture)}; 0,010004 -> 0,01: {cdBordaDeBaixo}");
					CorteDaSaga.Mudar(CorteDaSaga.PorcentoPadrao);

					// ---- 11q: o processo de bancada e o jogo de verdade
					CorteDaSagaNaBancadaDeTeste = false;
					bool cdNoJogo = CorteDaSagaValeNesteProcesso(processoDeBancada: false);
					CdAntes();
					bool cdSemBotao = !CorteDaSaga.Ligado && CdInteira(CdRazao(cdF));
					CorteDaSagaNaBancadaDeTeste = true;
					AtualizarOCorteDaSaga();
					bool cdComBotao = CorteDaSaga.Ligado && CdUmPorCento(CdRazao(cdF));
					AfirmarGn("11q. **NUM PROCESSO DE BANCADA O CORTE NASCE DESLIGADO, NO JOGO DE VERDADE NAO**: antes do Vegeta, sem o botao "
							  + "`CorteDaSagaNaBancadaDeTeste` a base e inteira e com ele e 1%; fora de bancada (a VPS, o DBJ.exe) ele vale sem botao nenhum",
							  ProcessoDeBancada.Value && cdNoJogo && cdSemBotao && cdComBotao,
							  $"processo de bancada {ProcessoDeBancada.Value}; jogo {cdNoJogo}; sem o botao inteiro {cdSemBotao}; com ele 1% {cdComBotao}");

					// ---- 11r: o `Assess Target`
					CdSemMarco(cdF);
					CdAntes();
					string cdLinhaAntes = LinhaDoGanhoPraAdmin(a);
					CdDepois();
					string cdLinhaDepois = LinhaDoGanhoPraAdmin(a);
					AfirmarGn("11r. **O `Assess Target` MOSTRA O GANHO JA CORTADO**: x0,01 antes do Vegeta (o padrao de 1%), x1 depois",
							  cdLinhaAntes.Contains($"ganho de poder x{0.01:0.###} ", StringComparison.Ordinal)
							  && cdLinhaDepois.Contains($"ganho de poder x{1:0.###} ", StringComparison.Ordinal),
							  $"antes: {cdLinhaAntes.Trim()} | depois: {cdLinhaDepois.Trim()}");

					// ---- 11s: o `Assess Target` com a porcentagem minima do admin (a revisao do pedido 300)
					CdAntes();
					CorteDaSaga.Mudar(CorteDaSaga.PorcentoMinimo);
					string cdLinhaNoMinimo = LinhaDoGanhoPraAdmin(a);
					CorteDaSaga.Mudar(CorteDaSaga.PorcentoPadrao);
					AfirmarGn("11s. **O `Assess Target` NAO ARREDONDA O CORTE PRA ZERO**: com 0,01% (o minimo do admin) a linha diz x0,0001, e nao x0",
							  cdLinhaNoMinimo.Contains($"ganho de poder x{0.0001:0.######} ", StringComparison.Ordinal),
							  cdLinhaNoMinimo.Trim());
				}
				finally
				{
					foreach (ServerPlayer cdChefe in ChefesNoMundo()) RemoverNpc(cdChefe);
					if (_moldes != null) _moldes.Cadeia = cdCadeia;
					_cadeia = cdCadeia;
					_sagas = cdSagas;
					_sagasPorRetomar = cdPorRetomar;
					_vilaoPorRetomar = cdVilao;
					SalvarSagas();   // o `sagas.json` de antes da familia de volta ao disco (a carga e a queda do Vegeta o regravaram)
					CorteDaSaga.Mudar(cdPorcento);
					CorteDaSagaNaBancadaDeTeste = false;
					AtualizarOCorteDaSaga();
					a.Race = cdRacaDoA;
					cdF.AbsorbBP = cdAbsorb;
					cdF.bp_milestone_mult = cdMarcoDoA;
					cdF.bp_milestones_done = cdMarcosDoA;
					n.Ficha.bp_milestone_mult = cdMarcoDoN;
					n.Ficha.bp_milestones_done = cdMarcosDoN;
					n.Ficha.KO = false;
					_prontoSuccaoG4.Remove(a.Id);
					PorBp(a, bp);
					PorBp(n, bp);
				}
			}

			// ---------------------------------------------------------------- 15. o aquecimento do self train
			// (2026-12-10, o pedido 364) O dono: *"uns jogadores comentaram q self train antes de um combate sparing faz eles ganharam um pouco
			// mais no spar por um tempo ... vamos transformar em um sistema real, self train acumula uma barra de aquecimento invisivel pros
			// jogadores, ao qual ao encher ela, o jogo avisa com uma cor amarela no chat q ele esta aquecido, e apos iniciar um combate ele
			// durante 5min vai ter 25% de ganhos a mais, tanto pve como pvp"*. O que eles sentiam era o acumulador escondido do DM
			// (`tmp_activ_gains`): as tres primeiras medidas provam que ele saiu; as outras, o sistema de verdade (`AquecimentoDoTreino`), pelos
			// caminhos de producao -- o `Treinar` de 5 Hz, o soco (`Atacar`, que passa pelo `FatorDaLuta`), o tique das reservas e o
			// `AccountStore`. Roda antes da 12: a barra e o prazo de A e B voltam a zero no fim, e o `PrepararParaMedir` os zera em toda medida.
			GD.Print("[ganho] -- 15) O AQUECIMENTO DO SELF TRAIN: 5 min de T enchem a barra, e a primeira troca arma 5 min de 25% a mais (dono, 2026-12-10) --");
			Fighter aqF = a.Ficha;
			ServerPlayer aqSaco = ForjarV2("SacoDoAquecido", longe + new Vec2(-6 * T, -3 * T), bp);
			// o que a familia mexe em A e em B e devolve no fim (o `UmMinuto` prepara o treino em 1x: o teto, a gravidade, a zona)
			double aqMarco = aqF.bp_milestone_mult, aqUpMod = aqF.UPMod, aqGravidade = aqF.Planetgrav, aqGravMult = aqF.gravmult;
			double aqMaestria = aqF.GravMastered, aqZona = aqF.zoneGainMult, aqBoost = aqF.BPBoost, aqVigorMax = aqF.maxstamina;
			double aqKiBase = aqF.baseKi, aqPotencial = aqF.hiddenpotential, aqZenkai = aqF.zenkaiGuardado;
			HashSet<string> aqMarcos = new(aqF.bp_milestones_done, aqF.bp_milestones_done.Comparer);
			int aqErrou = aqF.missedtrain, aqContaDaJanela = aqF.minuteshot_ig_ki;
			Facing aqUltimaDirecao = aqF.lastdir, aqDirecao = aqF.dir;
			bool aqJanela = aqF.minuteshot;
			double aqVidaDoB = b.Ficha.HP, aqVigorMaxDoB = b.Ficha.maxstamina;
			Vec2 aqOndeA = a.Pos, aqOndeB = b.Pos, aqOndeN = n.Pos;
			var aqTrocasDeAntes = new Dictionary<(int Agressor, int Vitima), long>(_ultimoAtaque);
			List<(Protocol.Fala Tom, string Texto)>? aqTonsDeAntes = EscutaDeTons;
			var aqTons = new List<(Protocol.Fala Tom, string Texto)>();
			EscutaDeTons = aqTons;
			string aqPasta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jandirus_aquecido_" + Guid.NewGuid().ToString("N"));
			try
			{
				foreach (ServerPlayer aqP in new[] { a, b })
				{
					aqP.Ficha.powerMod = 1;
					aqP.Ficha.relaxado = false;
					aqP.Knockback = true;
					aqP.Combate.Letal = false;
				}
				AfirmarGn("15. (o pedido 364, montagem) o saco do aquecido e um corpo sem dono, e A e B sao jogadores",
						  !EhJogador(aqSaco) && EhJogador(a) && EhJogador(b));
				// (2026-12-15, o pedido 390) Da ficha real ao leitor do cliente, inclusive sem scouter e sem outra mudanca no corpo.
				int AquecimentoNoFio(double carga, long ms)
				{
					var f = a.Ficha;
					var antes = (f.aquecimento, f.aquecidoAte);
					try
					{
						f.aquecimento = carga;
						f.aquecidoAte = NowMs() + ms;
						var escrita = new LiteNetLib.Utils.NetDataWriter();
						FichaVisivel(a).Write(escrita);
						return SheetState.Read(new LiteNetLib.Utils.NetDataReader(escrita.CopyData())).AquecimentoS;
					}
					finally { (f.aquecimento, f.aquecidoAte) = antes; }
				}
				AfirmarGn("AQ1. barra parcial sem tempo e barra cheia pronta",
					AquecimentoNoFio(0.99, -1) == 0 && AquecimentoNoFio(1, -1) == 300);
				var limiteDoTreino = new Fighter { aquecidoAte = 15101 };
				AfirmarGn("AQ2. o prazo prevalece ate o ultimo milissegundo e some ao expirar",
					AquecimentoNoFio(1, 119900) == 120 && AquecimentoDoTreino.SegundosNaTela(limiteDoTreino, 15100) == 1
					&& AquecimentoDoTreino.SegundosNaTela(limiteDoTreino, 15101) == 0);

				int aqCincoSegundos = (int)Math.Round(5 / SegundosPorFicha);
				bool AqCincoMinutos(long aqPrazo, long aqAntes) => aqPrazo - aqAntes >= 300_000 && aqPrazo - aqAntes < 305_000;
				int AqAvisos() => aqTons.Count(aqT => aqT.Tom == Protocol.Fala.AvisoDeAquecimento);
				string AqUltimoAviso() => aqTons.LastOrDefault(aqT => aqT.Tom == Protocol.Fala.AvisoDeAquecimento).Texto ?? "";
				// O TREINO DE A DO ZERO, no corredor: a ancora da atividade de antes sai (o primeiro passe poe uma nova onde ele esta), e o
				// `UmMinuto` sem passes faz o resto do preparo da familia 6 -- a gravidade em 1x, o teto longe, o vigor cheio, fora da briga
				void AqPreparar()
				{
					SoltarAAncoraDaAtividade(a, avisarOCliente: false);
					a.Pos = pista;
					a.Moving = false;
					UmMinuto(1, 1, passadas: 0);
				}
				// `aqQuantos` passes do `Treinar` de producao (o vigor cheio em cada um), treinando, meditando ou parado: o BP que entrou
				double AqPasses(int aqQuantos, bool aqTreina = true, bool aqMedita = false)
				{
					aqF.train = aqTreina;
					aqF.med = aqMedita;
					double aqAntes = aqF.BP;
					for (int aqI = 0; aqI < aqQuantos; aqI++)
					{
						aqF.stamina = aqF.maxstamina;
						Treinar(a);
					}
					aqF.train = aqF.med = false;
					return aqF.BP - aqAntes;
				}
				// UM SOCO DE PRODUCAO DE A em `aqAlvo`, que acabou de atacar A (a troca: o NPC que revida, ou o jogador), com o acumulador
				// escondido, a barra e o prazo de A dados, e a barra do alvo. O preparo e o do `SocoEm`; o acumulador volta a zero depois.
				SocoMedido AqSoco(ServerPlayer aqAlvo, double aqAcumulador = 0, double aqBarra = 0, long aqArmadoAte = 0, double aqBarraDoAlvo = 0)
				{
					SemMarca();
					foreach (ServerPlayer aqOutro in new[] { b, n, aqSaco })
						if (aqOutro != aqAlvo) Estacionar(aqOutro);
					PrepararParaMedir(a, bp);
					aqF.tmp_activ_gains = aqAcumulador;
					aqF.aquecimento = aqBarra;
					aqF.aquecidoAte = aqArmadoAte;
					PorBp(aqAlvo, bp);
					aqAlvo.Ficha.aquecimento = aqBarraDoAlvo;
					aqAlvo.Ficha.aquecidoAte = 0;
					aqAlvo.Ficha.HP = 100;
					aqAlvo.Ficha.KO = false;
					aqAlvo.Combate.Stun = 0;
					aqAlvo.Combate.Guardar(false);
					aqAlvo.TiquesDeVoo = 0;
					aqAlvo.Altitude = 0;
					aqAlvo.Ficha.expressedBP = 1_000;
					_ultimoAtaque[(aqAlvo.Id, a.Id)] = NowMs();
					a.Pos = pista;
					Encostar(a, aqAlvo, tiles: 1.0);
					string aqEstado = EstadoDeQuemMede(a);
					Atacar(a, Protocol.Golpe.Leve);
					aqF.tmp_activ_gains = 0;
					return new SocoMedido(aqF.BP - bp, 1, a.Combate.Recarga > 0, a.UltimoAlvo == aqAlvo.Id, aqEstado);
				}
				// O TIRO DIRETO NO `BlastGain` (o funil do Core que o acerto de ki chama), de direcao trocada -- o `missedtrain` cai a zero, o
				// caso em que o acumulador do DM pagava --, com a janela fechada e o mesmo sorteio: o BP que entrou (o Ki base volta)
				double AqTiro(double aqAcumulador)
				{
					PrepararParaMedir(a, bp);
					double aqKi = aqF.baseKi;
					aqF.tmp_activ_gains = aqAcumulador;
					aqF.minuteshot = false;
					aqF.minuteshot_ig_ki = 0;
					aqF.lastdir = Facing.South;
					aqF.dir = Facing.North;
					double aqAntes = aqF.BP;
					aqF.BlastGain(new Random(5));
					double aqGanho = aqF.BP - aqAntes;
					aqF.baseKi = aqKi;
					aqF.tmp_activ_gains = 0;
					return aqGanho;
				}
				// AS RESERVAS pelo tique de producao (`CuidarDaReservaDaLuta`), com os relogios a mao como os da familia 12: 5 s de luta quente
				// com a reserva acabada de pagar, o fator do inimigo em 1 e o prazo do aquecido dado. Devolve a reserva cheia, e a zera.
				double AqReserva(bool aqDoPvp, long aqPrazo)
				{
					a.ReservaDaLuta = a.ReservaDoPve = 0;
					a.FatorDoInimigoNoPvp = a.FatorDoInimigoNoPve = 1;
					aqF.aquecimento = 0;
					aqF.aquecidoAte = aqPrazo;
					long aqDesde = NowMs();
					if (aqDoPvp)
					{
						a.TrocouEm = a.ReservaPagaEm = a.GolpeNaTrocaEm = aqDesde;
						a.TrocouComNpcEm = a.ReservaDoPvePagaEm = 0;
					}
					else
					{
						a.TrocouComNpcEm = a.ReservaDoPvePagaEm = aqDesde;
						a.TrocouEm = a.ReservaPagaEm = a.GolpeNaTrocaEm = 0;
					}
					for (int aqTique = 0; aqTique < aqCincoSegundos; aqTique++) CuidarDaReservaDaLuta(a);
					double aqCheia = aqDoPvp ? a.ReservaDaLuta : a.ReservaDoPve;
					a.ReservaDaLuta = a.ReservaDoPve = 0;
					return aqCheia;
				}

				// ---- 15a-15c: o acumulador escondido do DM saiu das tres contas
				AqPreparar();
				SocoMedido aqSocoCheio = AqSoco(aqSaco, aqAcumulador: 3_000), aqSocoVazio = AqSoco(aqSaco);
				AfirmarGn("15a. (o pedido 364) **O ACUMULADOR ESCONDIDO NAO RENDE MAIS NO SOCO**: o soco num NPC que revidou, com o `tmp_activ_gains` "
						  + "em 3000, rende o mesmo que com ele em zero (o DM pagava 25x)",
						  aqSocoCheio.Acertou && aqSocoVazio.Acertou && aqSocoVazio.Ganho > 0 && Bate(aqSocoCheio.Ganho, aqSocoVazio.Ganho),
						  $"com 3000 x{Vezes(aqSocoCheio.Ganho, aqSocoVazio.Ganho):0.####}; {aqSocoCheio} | zerado {aqSocoVazio}");
				AqPreparar();
				aqF.missedtrain = 0;
				aqF.tmp_activ_gains = 3_000;
				double aqPasseCheio = AqPasses(1);
				aqF.tmp_activ_gains = 0;
				AqPreparar();
				aqF.missedtrain = 0;
				double aqPasseVazio = AqPasses(1);
				AfirmarGn("15b. (o pedido 364) **...NEM NO PASSE DE T**: um passe do `Treinar` de producao com o acumulador em 3000 (e o `missedtrain` "
						  + "em zero, o caso em que o DM pagava) rende o mesmo que com ele em zero",
						  aqPasseVazio > 0 && Bate(aqPasseCheio, aqPasseVazio), $"com 3000 +{aqPasseCheio:0.##########}, zerado +{aqPasseVazio:0.##########}");
				double aqTiroCheio = AqTiro(3_000), aqTiroVazio = AqTiro(0);
				AfirmarGn("15c. (o pedido 364) **...NEM NO TIRO**: o `BlastGain` de direcao trocada com o acumulador em 3000 rende o mesmo que com ele "
						  + "em zero (o mesmo sorteio, a janela fechada)",
						  aqTiroVazio > 0 && Bate(aqTiroCheio, aqTiroVazio), $"com 3000 +{aqTiroCheio:0.##########}, zerado +{aqTiroVazio:0.##########}");

				// ---- 15d-15f: so o T pago enche a barra, em 5 minutos, e o aviso sai uma vez
				AqPreparar();
				int aqAvisosAntes = AqAvisos();
				double aqGanhoDoT = AqPasses(1_499);
				double aqQuase = aqF.aquecimento;
				bool aqCaladoAntes = AqAvisos() == aqAvisosAntes;
				aqGanhoDoT += AqPasses(1);
				bool aqEncheu = aqF.aquecimento == 1 && AqAvisos() == aqAvisosAntes + 1 && AqUltimoAviso() == AquecimentoDoTreino.Frase();
				aqGanhoDoT += AqPasses(300);
				double aqBarraDoT = aqF.aquecimento;
				AfirmarGn("15d. (o pedido 364) **5 MINUTOS DE T ENCHEM A BARRA E AVISAM UMA VEZ, NO TOM DO AQUECIDO**: 1499 passes ainda nao, o 1500o "
						  + "enche e avisa (a frase do `AquecimentoDoTreino`), e mais um minuto de T nao avisa de novo",
						  aqGanhoDoT > 0 && aqQuase is > 0.99 and < 1 && aqCaladoAntes && aqEncheu && aqBarraDoT == 1 && AqAvisos() == aqAvisosAntes + 1,
						  $"1499 passes: {aqQuase:0.#####}; encheu {aqEncheu}; barra {aqBarraDoT:0.#####}; avisos {AqAvisos() - aqAvisosAntes}; '{AqUltimoAviso()}'");
				AqPreparar();
				int aqAvisosDaMeditacao = AqAvisos();
				double aqMeditou = AqPasses(1_500, aqTreina: false, aqMedita: true);
				AfirmarGn("15e. (o pedido 364) **MEDITAR NAO AQUECE**: 5 minutos de meditacao de producao rendem, e a barra fica em zero, sem aviso",
						  aqMeditou > 0 && aqF.aquecimento == 0 && AqAvisos() == aqAvisosDaMeditacao,
						  $"meditou +{aqMeditou:0.##########}; barra {aqF.aquecimento:0.#####}; avisos {AqAvisos() - aqAvisosDaMeditacao}");
				AqPreparar();
				int aqAvisosParado = AqAvisos();
				AqPasses(1_500, aqTreina: false);
				AfirmarGn("15f. (o pedido 364) **FICAR PARADO NAO AQUECE**: 5 minutos de passes parado (o buffer do parado enche) e a barra fica em "
						  + "zero, sem aviso",
						  aqF.BPBuffer > 0 && aqF.aquecimento == 0 && AqAvisos() == aqAvisosParado,
						  $"buffer {aqF.BPBuffer:0.##########}; barra {aqF.aquecimento:0.#####}; avisos {AqAvisos() - aqAvisosParado}");

				// ---- 15g-15k: a primeira troca com a barra cheia arma 5 minutos de 1,25x
				SocoMedido aqFrioNoNpc = AqSoco(aqSaco);
				long aqAntesDoNpc = NowMs();
				SocoMedido aqQuenteNoNpc = AqSoco(aqSaco, aqBarra: aqBarraDoT);
				AfirmarGn("15g. (o pedido 364) **A PRIMEIRA TROCA COM UM NPC ARMA O AQUECIDO**: com a barra que o T encheu, o soco num NPC que revidou "
						  + "rende 1,25x o de sempre, gasta a barra e arma 5 minutos",
						  aqFrioNoNpc.Acertou && aqQuenteNoNpc.Acertou && Bate(aqQuenteNoNpc.Ganho, 1.25 * aqFrioNoNpc.Ganho) && aqF.aquecimento == 0
						  && AqCincoMinutos(aqF.aquecidoAte, aqAntesDoNpc),
						  $"x{Vezes(aqQuenteNoNpc.Ganho, aqFrioNoNpc.Ganho):0.####}; barra {aqF.aquecimento:0.#####}; prazo +{aqF.aquecidoAte - aqAntesDoNpc} ms");
				SocoMedido aqFrioNaTroca = AqSoco(b);
				long aqAntesDaTroca = NowMs();
				SocoMedido aqQuenteNaTroca = AqSoco(b, aqBarra: 1, aqBarraDoAlvo: 1);
				AfirmarGn("15h. (o pedido 364) **A TROCA ENTRE JOGADORES ARMA O AQUECIDO DE QUEM BATE**: com a barra cheia, o soco na troca rende 1,25x "
						  + "o de sempre, gasta a barra e arma 5 minutos",
						  aqFrioNaTroca.Acertou && aqQuenteNaTroca.Acertou && Bate(aqQuenteNaTroca.Ganho, 1.25 * aqFrioNaTroca.Ganho)
						  && aqF.aquecimento == 0 && AqCincoMinutos(aqF.aquecidoAte, aqAntesDaTroca),
						  $"x{Vezes(aqQuenteNaTroca.Ganho, aqFrioNaTroca.Ganho):0.####}; barra {aqF.aquecimento:0.#####}; "
						  + $"prazo +{aqF.aquecidoAte - aqAntesDaTroca} ms");
				AfirmarGn("15i. (o pedido 364) **...E O DE QUEM APANHA**: o alvo da troca, com a barra cheia, tambem gasta a barra e arma os 5 minutos dele",
						  b.Ficha.aquecimento == 0 && AqCincoMinutos(b.Ficha.aquecidoAte, aqAntesDaTroca),
						  $"barra de B {b.Ficha.aquecimento:0.#####}; prazo de B +{b.Ficha.aquecidoAte - aqAntesDaTroca} ms");
				AqPreparar();
				AqPasses(900);
				double aqMeia = aqF.aquecimento;
				SocoMedido aqFrioDaMeia = AqSoco(aqSaco), aqComAMeia = AqSoco(aqSaco, aqBarra: aqMeia);
				AfirmarGn("15j. (o pedido 364) **A BARRA PELA METADE NAO ARMA**: 3 minutos de T enchem 60%, e a troca com o NPC rende o de sempre, "
						  + "sem prazo, com a barra intacta",
						  aqMeia is > 0.55 and < 0.65 && aqComAMeia.Acertou && Bate(aqComAMeia.Ganho, aqFrioDaMeia.Ganho) && aqF.aquecidoAte == 0
						  && aqF.aquecimento == aqMeia,
						  $"barra {aqMeia:0.#####}; x{Vezes(aqComAMeia.Ganho, aqFrioDaMeia.Ganho):0.####}; prazo {aqF.aquecidoAte}");
				SocoMedido aqFrioDoPrazo = AqSoco(aqSaco);
				SocoMedido aqDentroDoPrazo = AqSoco(aqSaco, aqArmadoAte: NowMs() + 5_000);
				SocoMedido aqForaDoPrazo = AqSoco(aqSaco, aqArmadoAte: NowMs() - 5_000);
				AfirmarGn("15k. (o pedido 364) **O AQUECIDO VALE ATE O PRAZO**: armado ate daqui a 5 s o soco rende 1,25x; vencido ha 5 s, o de sempre",
						  aqDentroDoPrazo.Acertou && aqForaDoPrazo.Acertou && Bate(aqDentroDoPrazo.Ganho, 1.25 * aqFrioDoPrazo.Ganho)
						  && Bate(aqForaDoPrazo.Ganho, aqFrioDoPrazo.Ganho),
						  $"dentro x{Vezes(aqDentroDoPrazo.Ganho, aqFrioDoPrazo.Ganho):0.####}; vencido x{Vezes(aqForaDoPrazo.Ganho, aqFrioDoPrazo.Ganho):0.####}");

				// ---- 15l-15m: as reservas da luta enchem 1,25x com o aquecido armado
				double aqReservaQuente = AqReserva(aqDoPvp: true, NowMs() + 60_000), aqReservaFria = AqReserva(aqDoPvp: true, 0);
				AfirmarGn("15l. (o pedido 364) **O AQUECIDO ENCHE A RESERVA DA LUTA 1,25x**: 5 s de troca quente entre jogadores, pelo tique de producao",
						  aqReservaFria > 0 && Bate(aqReservaQuente, 1.25 * aqReservaFria), $"x{Vezes(aqReservaQuente, aqReservaFria):0.####}");
				double aqPveQuente = AqReserva(aqDoPvp: false, NowMs() + 60_000), aqPveFria = AqReserva(aqDoPvp: false, 0);
				AfirmarGn("15m. (o pedido 364) **...E A RESERVA DO PVE 1,25x**: 5 s de luta contra NPC, pelo tique de producao",
						  aqPveFria > 0 && Bate(aqPveQuente, 1.25 * aqPveFria), $"x{Vezes(aqPveQuente, aqPveFria):0.####}");

				// ---- 15n: o save leva a barra e o prazo, e nao o acumulador
				PrepararParaMedir(a, bp);
				aqF.tmp_activ_gains = 3_000;
				aqF.aquecimento = 0.4;
				long aqPrazoSalvo = NowMs() + 123_000;
				aqF.aquecidoAte = aqPrazoSalvo;
				CharacterSave aqSalvo = AccountStore.DeJogador(a, NowMs());
				aqSalvo.Ficha = FichaSemOsBuffs(a);
				var aqConta = new AccountSave { Conta = "bancada_aquecido" };
				aqConta.Slots[0] = aqSalvo;
				new AccountStore(aqPasta).Gravar(aqConta);
				Fighter? aqVolta = new AccountStore(aqPasta).Carregar("bancada_aquecido")?.Slots[0]?.Ficha;
				aqF.tmp_activ_gains = 0;
				AfirmarGn("15n. (o pedido 364) **O SAVE LEVA A BARRA E O PRAZO, E NAO O ACUMULADOR**: o `AccountStore` grava a ficha e a le de volta "
						  + "com a barra em 0,4 e o prazo, e o `tmp_activ_gains` (3000 na hora de gravar) volta zero",
						  aqVolta != null && !ReferenceEquals(aqVolta, aqF) && aqVolta.aquecimento == 0.4 && aqVolta.aquecidoAte == aqPrazoSalvo
						  && aqVolta.tmp_activ_gains == 0,
						  aqVolta == null ? "a conta nao voltou"
						  : $"barra {aqVolta.aquecimento}; prazo {aqVolta.aquecidoAte - aqPrazoSalvo} ms do gravado; acumulador {aqVolta.tmp_activ_gains}");

				// ---- 15o: o NPC que treina nao aquece
				int aqAvisosDoSaco = AqAvisos();
				aqSaco.Ficha.train = true;
				for (int aqPasse = 0; aqPasse < 1_500; aqPasse++)
				{
					aqSaco.Ficha.stamina = aqSaco.Ficha.maxstamina;
					Treinar(aqSaco);
				}
				bool aqSacoTreinou = aqSaco.Ficha.train && aqSaco.Ficha.stamina < aqSaco.Ficha.maxstamina;
				aqSaco.Ficha.train = false;
				AfirmarGn("15o. (o pedido 364) **O NPC QUE TREINA NAO AQUECE**: 5 minutos de T de producao num corpo sem dono (o vigor cai a cada "
						  + "passe) e a barra dele fica em zero, sem aviso",
						  aqSacoTreinou && aqSaco.Ficha.aquecimento == 0 && AqAvisos() == aqAvisosDoSaco,
						  $"treinou {aqSacoTreinou}; barra {aqSaco.Ficha.aquecimento:0.#####}; avisos {AqAvisos() - aqAvisosDoSaco}");
			}
			finally
			{
				EscutaDeTons = aqTonsDeAntes;
				_ultimoAtaque.Clear();
				foreach (var aqTroca in aqTrocasDeAntes) _ultimoAtaque[aqTroca.Key] = aqTroca.Value;
				SoltarAAncoraDaAtividade(a, avisarOCliente: false);
				if (_players.ContainsKey(aqSaco.Id)) RemoverNpc(aqSaco);
				try
				{
					if (System.IO.Directory.Exists(aqPasta)) System.IO.Directory.Delete(aqPasta, recursive: true);
				}
				catch (Exception aqErro) { GD.PushWarning($"[ganho] nao apaguei '{aqPasta}': {aqErro.Message}"); }
				foreach (ServerPlayer aqP in new[] { a, b })
				{
					aqP.Ficha.aquecimento = aqP.Ficha.aquecidoAte = 0;
					aqP.Ficha.tmp_activ_gains = 0;
					aqP.Ficha.train = aqP.Ficha.med = false;
					aqP.Ficha.powerMod = 1;
					aqP.Ficha.relaxado = false;
					aqP.Knockback = true;
					aqP.Combate.Letal = false;
					aqP.ReservaDaLuta = aqP.ReservaDoPve = 0;
					aqP.TrocouEm = aqP.ReservaPagaEm = aqP.GolpeNaTrocaEm = 0;
					aqP.TrocouComNpcEm = aqP.ReservaDoPvePagaEm = 0;
					aqP.FatorDoInimigoNoPvp = aqP.FatorDoInimigoNoPve = 1;
				}
				aqF.bp_milestone_mult = aqMarco;
				aqF.bp_milestones_done = aqMarcos;
				aqF.UPMod = aqUpMod;
				aqF.Planetgrav = aqGravidade;
				aqF.gravmult = aqGravMult;
				aqF.GravMastered = aqMaestria;
				aqF.zoneGainMult = aqZona;
				aqF.BPBoost = aqBoost;
				aqF.maxstamina = aqVigorMax;
				aqF.baseKi = aqKiBase;
				aqF.hiddenpotential = aqPotencial;
				aqF.zenkaiGuardado = aqZenkai;
				aqF.missedtrain = aqErrou;
				aqF.minuteshot = aqJanela;
				aqF.minuteshot_ig_ki = aqContaDaJanela;
				aqF.lastdir = aqUltimaDirecao;
				aqF.dir = aqDirecao;
				b.Ficha.HP = aqVidaDoB;
				b.Ficha.maxstamina = aqVigorMaxDoB;
				b.Ficha.KO = false;
				b.Combate.Stun = 0;
				b.TiquesDeVoo = 0;
				PorBp(a, bp);
				PorBp(b, bp);
				a.Ficha.stamina = a.Ficha.maxstamina;
				b.Ficha.stamina = b.Ficha.maxstamina;
				a.Pos = aqOndeA;
				b.Pos = aqOndeB;
				n.Pos = aqOndeN;
			}

			// ---------------------------------------------------------------- 12. o inimigo muito mais fraco
			// (2026-12-07, o pedido 308) O dono: *"quando um player luta em 100% eles ganham o maximo de poder, ate ai beleza, mas isso acontece ate
			// quando eles sao mt mais fortes q o outro player ... entao os ganhos deveriam ser menores quando o jogador/npc inimigo e mt mais fraco,
			// entre 90% e 100% da sua forcar os ganhos podem se manter em 1x, abaixo disso os ganhos comecam a cair ate chegar em 10% de ganhos"*. A
			// curva pura (`PoderEmUso.FatorDoInimigoFraco`) e, pelos caminhos de producao, o soco, o golpe levado, a troca, o ki, o bicho, o NPC que
			// ganha e as reservas. A razao e a do gap: o poder EXPRESSO do inimigo sobre o de quem ganha (que fica em 1.000, como em toda a bancada).
			// Os corpos forjados destas familias moram num canto fora da pista e voltam pra ele depois de cada medida (o soco acha o mais perto).
			GD.Print("[ganho] -- 12) O INIMIGO MUITO MAIS FRACO RENDE MENOS: 1x de 90% do seu poder pra cima, uma reta ate o piso de 10% (dono, 2026-12-07) --");
			List<ServerPlayer> ieForjados = [];
			ServerPlayer IeForjado(string nome)
			{
				ServerPlayer x = ForjarV2(nome, longe + new Vec2(-6 * T, (3 + 2 * ieForjados.Count) * T), bp);
				ieForjados.Add(x);
				return x;
			}
			ServerPlayer? ieLeao = null;
			try
			{
				foreach (ServerPlayer p in new[] { a, b })
				{
					p.Ficha.powerMod = 1;
					p.Ficha.relaxado = false;
					p.Knockback = true;
					p.Combate.Letal = false;
				}
				bool IePerto(double medido, double esperado) => esperado > 0 && Math.Abs(medido / esperado - 1) < 0.03;
				bool IeExato(double medido, double esperado) => Math.Abs(medido - esperado) < 1e-9;
				double IeRazao(double medido, double regua) => regua > 0 ? medido / regua : 0;
				double IeCurva(double razao) => PoderEmUso.FatorDoInimigoFraco(razao);
				int ieCincoSegundos = (int)Math.Round(5 / SegundosPorFicha);
				double iePorSegundoPvp = GainKnobs.ReservaPorSegundo, iePorSegundoPve = GainKnobs.ReservaPorSegundo * GainKnobs.ReservaNoPve;

				// O SOCO DE A NUM CORPO FORJADO, com o poder expresso dado (A em 1.000); o corpo volta pro canto dele, e de pe
				SocoMedido IeSocoNo(ServerPlayer x, double expresso)
				{
					Vec2 canto = x.Pos;
					try { return SocoEm(a, x, expressoDoAlvo: expresso); }
					finally
					{
						x.Pos = canto;
						x.Ficha.KO = false;
					}
				}
				// O GOLPE QUE A LEVA DE UM CORPO FORJADO com o poder expresso dado (A em 1.000): o BP que A ganhou com o golpe que encostou, ou -1
				double IeApanhaDe(ServerPlayer x, double expresso)
				{
					Estacionar(b, n);
					Vec2 canto = x.Pos;
					try
					{
						(bool encostou, double ganho) = GanhoDeQuemApanha(x, a, pista, bp, expressoDeQuemBate: expresso);
						return encostou ? ganho : -1;
					}
					finally
					{
						x.Pos = canto;
						x.Ficha.KO = false;
					}
				}
				// AS RESERVAS pelos tiques de producao (`CuidarDaReservaDaLuta`), com os relogios a mao como nas familias 9 e 10: 5 s de luta quente,
				// com a reserva acabada de pagar. O fator do inimigo NAO e escrito aqui: e o que o golpe de producao gravou na ultima troca marcada.
				double IeEncherOPvp(ServerPlayer p)
				{
					p.ReservaDaLuta = p.ReservaDoPve = 0;
					long desde = NowMs();
					p.TrocouEm = p.ReservaPagaEm = p.GolpeNaTrocaEm = desde;
					p.TrocouComNpcEm = p.ReservaDoPvePagaEm = 0;
					for (int i = 0; i < ieCincoSegundos; i++) CuidarDaReservaDaLuta(p);
					return p.ReservaDaLuta;
				}
				double IeEncherOPve(ServerPlayer p)
				{
					p.ReservaDaLuta = p.ReservaDoPve = 0;
					long desde = NowMs();
					p.TrocouComNpcEm = p.ReservaDoPvePagaEm = desde;
					p.TrocouEm = p.ReservaPagaEm = p.GolpeNaTrocaEm = 0;   // sem troca com jogador: a do PvP nao enche e nao toma o tique
					for (int i = 0; i < ieCincoSegundos; i++) CuidarDaReservaDaLuta(p);
					return p.ReservaDoPve;
				}

				// ---- a regua: o soco de cada jogador num NPC do mesmo poder expresso (o NPC da bancada, 1.000 contra 1.000)
				SocoMedido ieIgualA = SocoEm(a, n), ieIgualB = SocoEm(b, n);
				Estacionar(n);
				double ieUnidadeA = ieIgualA.Ganho, ieUnidadeB = ieIgualB.Ganho;
				AfirmarGn("12. (montagem) o soco de cada jogador num NPC do mesmo poder expresso acerta e rende -- a regua das razoes das familias 12 e 13",
						  ieIgualA.Acertou && ieUnidadeA > 0 && ieIgualB.Acertou && ieUnidadeB > 0, $"A {ieIgualA} | B {ieIgualB}");

				// ---- a curva pura, nos pontos do dono
				AfirmarGn("12a. (o pedido 308) DE 90% DO SEU PODER PRA CIMA O INIMIGO RENDE O GANHO INTEIRO -- a curva da 1 com ele a 200%, 100%, 95% e 90%",
						  IeExato(IeCurva(2), 1) && IeExato(IeCurva(1), 1) && IeExato(IeCurva(0.95), 1) && IeExato(IeCurva(0.9), 1),
						  $"200% {IeCurva(2):0.######}, 100% {IeCurva(1):0.######}, 95% {IeCurva(0.95):0.######}, 90% {IeCurva(0.9):0.######}");
				AfirmarGn("12b. (o pedido 308) ABAIXO DE 90% O GANHO CAI NUMA RETA ATE O PISO -- com o inimigo a 50% a curva da 0,55, e a 20% da 0,2125",
						  IeExato(IeCurva(0.5), 0.55) && IeExato(IeCurva(0.2), 0.2125), $"50% {IeCurva(0.5):0.######}, 20% {IeCurva(0.2):0.######}");
				AfirmarGn("12c. (o pedido 308) COM O INIMIGO A 10% DO SEU PODER OU MENOS O GANHO FICA NO PISO -- a curva da 0,1 a 10% e a 1%",
						  IeExato(IeCurva(0.1), 0.1) && IeExato(IeCurva(0.01), 0.1), $"10% {IeCurva(0.1):0.######}, 1% {IeCurva(0.01):0.######}");

				// ---- o soco de producao de A num NPC mais fraco: a 50% e a 1% do poder dele
				ServerPlayer ieSaco = IeForjado("SacoMaisFraco");
				SocoMedido ieSacoIgual = IeSocoNo(ieSaco, 1_000), ieSacoMetade = IeSocoNo(ieSaco, 500), ieSacoMinusculo = IeSocoNo(ieSaco, 10);
				AfirmarGn("12d. (o pedido 308) O SOCO NUM NPC COM METADE DO SEU PODER RENDE 0,55 DO SOCO NELE IGUAL -- o mesmo NPC, pelo soco de producao",
						  ieSacoIgual.Acertou && ieSacoMetade.Acertou && ieSacoIgual.Ganho > 0 && IePerto(ieSacoMetade.Ganho, 0.55 * ieSacoIgual.Ganho),
						  $"a 50% x{IeRazao(ieSacoMetade.Ganho, ieSacoIgual.Ganho):0.####}; igual {ieSacoIgual} | a 50% {ieSacoMetade}");
				AfirmarGn("12e. (o pedido 308) O SOCO NUM NPC COM 1% DO SEU PODER RENDE O PISO, 0,1 DO SOCO NELE IGUAL -- o muito mais fraco quase nao ensina",
						  ieSacoIgual.Ganho > 0 && ieSacoMinusculo.Acertou && IePerto(ieSacoMinusculo.Ganho, 0.1 * ieSacoIgual.Ganho),
						  $"a 1% x{IeRazao(ieSacoMinusculo.Ganho, ieSacoIgual.Ganho):0.####}; {ieSacoMinusculo}");

				// ---- o golpe que A LEVA de um NPC mais fraco (o ganho de quem apanha, pelo `quemGanha`)
				ServerPlayer ieBatedor = IeForjado("BatedorMaisFraco");
				double ieApanhaIgual = IeApanhaDe(ieBatedor, 1_000), ieApanhaFraco = IeApanhaDe(ieBatedor, 500);
				AfirmarGn("12f. (o pedido 308) QUEM APANHA DE UM NPC COM METADE DO SEU PODER GANHA 0,55 DO QUE GANHA APANHANDO DELE IGUAL -- o golpe que encosta",
						  ieApanhaIgual > 0 && IePerto(ieApanhaFraco, 0.55 * ieApanhaIgual),
						  $"dele igual {ieApanhaIgual:0.##########}, dele a 50% {ieApanhaFraco:0.##########} (x{IeRazao(ieApanhaFraco, ieApanhaIgual):0.####})");

				// ---- o pacote de ki que encosta num NPC mais fraco (a bola de producao, voando pelos tiques de producao)
				ServerPlayer ieAlvoDoKi = IeForjado("AlvoDoKiMaisFraco");
				Vec2 ieCantoDoKi = ieAlvoDoKi.Pos;
				Estacionar(b, n);
				ieAlvoDoKi.Pos = pista + new Vec2(6 * T, 0);
				ieAlvoDoKi.Facing = Facing.West;
				ieAlvoDoKi.Ficha.expressedBP = 500;
				TiroMedido ieKi = UmTiro(a, pista, Facing.East, bp);
				ieAlvoDoKi.Pos = ieCantoDoKi;
				ieAlvoDoKi.Ficha.KO = false;
				AfirmarGn("12i. (o pedido 308) O PACOTE DE KI QUE ACERTA UM NPC COM METADE DO SEU PODER PAGA COM O PESO 0,55 -- a bola de producao",
						  ieKi.Saiu && ieKi.Fim == FimDeProjetil.Acertou && ieKi.NoFim > 0 && ieKi.Pendentes == 0 && IeExato(ieKi.Fator, 0.55), ieKi.ToString());

				// ---- o bicho mais fraco e inimigo como qualquer NPC
				ieLeao = NascerNpc("animal_leao", terra, longe + new Vec2(-12 * T, 3 * T), 308);
				if (ieLeao is { } ieL)
				{
					SocoMedido ieLeaoIgual = IeSocoNo(ieL, 1_000), ieLeaoMetade = IeSocoNo(ieL, 500);
					AfirmarGn("12j. (o pedido 308) O BICHO MAIS FRACO E INIMIGO COMO QUALQUER NPC -- o soco num leao com metade do seu poder rende 0,55 do nele igual",
							  EhAnimal(ieL) && ieLeaoIgual.Acertou && ieLeaoMetade.Acertou && ieLeaoIgual.Ganho > 0
							  && IePerto(ieLeaoMetade.Ganho, 0.55 * ieLeaoIgual.Ganho),
							  $"a 50% x{IeRazao(ieLeaoMetade.Ganho, ieLeaoIgual.Ganho):0.####}; igual {ieLeaoIgual} | a 50% {ieLeaoMetade}");
				}
				else AfirmarGn("12j. (montagem) o leao da bancada nasceu", false);

				// ---- o NPC que ganha continua com 1: o jogador com 1% do poder dele nao lhe corta nada (e o jogador, o fraco, fica com 1)
				ServerPlayer ieNpcQueGanha = IeForjado("NpcQueGanha");
				a.Ficha.expressedBP = 10;
				ieNpcQueGanha.Ficha.expressedBP = 1_000;
				double ieNpcBatendo = FatorDaLuta(ieNpcQueGanha, a), ieNpcApanhando = FatorDaLuta(a, ieNpcQueGanha, quemGanha: ieNpcQueGanha);
				double ieJogadorFraco = FatorDaLuta(a, ieNpcQueGanha);
				AfirmarGn("12k. (o pedido 308) O NPC QUE GANHA CONTINUA COM 1 -- batendo e apanhando de um jogador com 1% do poder dele -- e o jogador fraco fica com 1",
						  ieNpcBatendo == 1 && ieNpcApanhando == 1 && ieJogadorFraco == 1,
						  $"o NPC batendo {ieNpcBatendo}, apanhando {ieNpcApanhando}; o jogador {ieJogadorFraco}");
				a.Ficha.expressedBP = 1_000;

				// ---- a barra baixada ate o fraco (o botao "Igualar ao alvo"): A com a barra a 50% expressa 500, e o NPC tambem. A razao e a do poder
				// EXPRESSO, e expressando o mesmo que ele o fator e 1 -- fica so a perda da barra (o pedido 162). Escolha do pedido 308, que o dono
				// confirmou em 2026-12-07 (*"Poder em uso"*): esta regua a DOCUMENTA (uma razao pelo poder SEM a barra de quem ganha poria o corte de
				// 0,55 por cima e reprovaria aqui).
				a.Ficha.powerMod = 0.5;
				SocoMedido ieComABarra = SocoEm(a, n, expressoDoAlvo: 500, expressoDeQuemBate: 500);
				a.Ficha.powerMod = 1;
				Estacionar(n);
				double ieSoABarra = GainKnobs.TrocaNoPiso + (1 - GainKnobs.TrocaNoPiso) * (0.5 - PoderEmUso.Piso) / (PoderEmUso.Cheio - PoderEmUso.Piso);
				AfirmarGn("12l. (o pedido 308) QUEM BAIXA A BARRA ATE O PODER DO INIMIGO EXPRESSA O MESMO QUE ELE E FICA SO COM A PERDA DA BARRA -- a 50%, sem o corte",
						  ieComABarra.Acertou && IePerto(ieComABarra.Ganho, ieSoABarra * ieUnidadeA),
						  $"x{IeRazao(ieComABarra.Ganho, ieUnidadeA):0.####} o soco num igual (a barra so, {ieSoABarra:0.####}); {ieComABarra}");

				// ---- a troca entre jogadores: o forte (A) com o fraco (B, metade do poder de A) -- o forte perde, o fraco fica com o gap de hoje; e a
				// reserva de cada um enche pelo fator do inimigo que a ultima troca marcada gravou nele
				_ultimoAtaque[(b.Id, a.Id)] = NowMs();   // B atacou A ha um instante: a troca esta viva
				SocoMedido ieForteNoFraco = SocoEm(a, b, expressoDoAlvo: 500);
				AfirmarGn("12g. (o pedido 308) NA TROCA O FORTE QUE BATE NUM JOGADOR COM METADE DO PODER DELE RENDE 0,55 DA TROCA -- 1,1x o soco num NPC igual",
						  ieForteNoFraco.Acertou && IePerto(ieForteNoFraco.Ganho, GainKnobs.GanhoDaTrocaPvp * 0.55 * ieUnidadeA),
						  $"x{IeRazao(ieForteNoFraco.Ganho, ieUnidadeA):0.####} o soco num NPC igual; {ieForteNoFraco}");
				double ieReservaDoForte = IeEncherOPvp(a);
				AfirmarGn("12m. (o pedido 308) A RESERVA DO PvP DE QUEM BATEU NUM JOGADOR COM METADE DO PODER DELE ENCHE 0,55 DO DE SEMPRE -- 5 s de troca quente",
						  IePerto(ieReservaDoForte, 5 * iePorSegundoPvp * 0.55),
						  $"guardou {ieReservaDoForte:0.###}, esperado {5 * iePorSegundoPvp * 0.55:0.###} (o de sempre {5 * iePorSegundoPvp:0.###})");
				_ultimoAtaque[(b.Id, a.Id)] = NowMs();
				SocoMedido ieForteNoIgual = SocoEm(a, b);
				double ieReservaDepoisDoIgual = IeEncherOPvp(a);
				AfirmarGn("12o. (o pedido 308) ...E VOLTA A ENCHER INTEIRA DEPOIS DE UMA TROCA COM UM JOGADOR IGUAL -- o fator e o da ultima troca, e nao fica",
						  ieForteNoIgual.Acertou && IePerto(ieReservaDepoisDoIgual, 5 * iePorSegundoPvp),
						  $"guardou {ieReservaDepoisDoIgual:0.###}, esperado {5 * iePorSegundoPvp:0.###}; {ieForteNoIgual}");
				_ultimoAtaque[(a.Id, b.Id)] = NowMs();   // A atacou B ha um instante: o soco de B esta na troca
				SocoMedido ieFracoNoForte = SocoEm(b, a, expressoDoAlvo: 2_000);
				AfirmarGn("12h. (o pedido 308) ...E O FRACO QUE BATE NUM JOGADOR COM O DOBRO DO PODER DELE NAO PERDE NADA -- a troca vezes o gap de hoje, 4x o NPC igual",
						  ieFracoNoForte.Acertou && Math.Abs(ieFracoNoForte.Mult - GainKnobs.FightGainCap) < 1e-9
						  && IePerto(ieFracoNoForte.Ganho, GainKnobs.GanhoDaTrocaPvp * GainKnobs.FightGainCap * ieUnidadeB),
						  $"x{IeRazao(ieFracoNoForte.Ganho, ieUnidadeB):0.####} o soco num NPC igual; {ieFracoNoForte}");
				double ieReservaDeQuemApanhou = IeEncherOPvp(a);
				AfirmarGn("12n. (o pedido 308) A TROCA MARCA OS DOIS -- o forte que so APANHOU do jogador com metade do poder dele tambem enche a reserva do PvP a 0,55",
						  IePerto(ieReservaDeQuemApanhou, 5 * iePorSegundoPvp * 0.55),
						  $"guardou {ieReservaDeQuemApanhou:0.###}, esperado {5 * iePorSegundoPvp * 0.55:0.###}");

				// ---- a reserva do PvE: o soco de producao num NPC que revidou grava o fator dele
				ServerPlayer ieQueRevida = IeForjado("FracoQueRevida");
				a.TrocouComNpcEm = 0;
				_ultimoAtaque[(ieQueRevida.Id, a.Id)] = NowMs();   // o NPC fraco atacou A ha um instante
				SocoMedido ieNoFracoQueRevida = IeSocoNo(ieQueRevida, 500);
				bool ieMarcouOFraco = a.TrocouComNpcEm > 0;
				double ieReservaPveDoFraco = IeEncherOPve(a);
				AfirmarGn("12p. (o pedido 308) A RESERVA DO PvE ENCHE PELO NPC DA ULTIMA TROCA -- depois do soco num NPC que revidou, com metade do seu poder, 0,55",
						  ieNoFracoQueRevida.Acertou && ieMarcouOFraco && IePerto(ieReservaPveDoFraco, 5 * iePorSegundoPve * 0.55),
						  $"marcou {ieMarcouOFraco}; guardou {ieReservaPveDoFraco:0.###}, esperado {5 * iePorSegundoPve * 0.55:0.###}; {ieNoFracoQueRevida}");
				a.TrocouComNpcEm = 0;
				_ultimoAtaque[(n.Id, a.Id)] = NowMs();   // o NPC da bancada (igual) atacou A ha um instante
				SocoMedido ieNoIgualQueRevida = SocoEm(a, n);
				Estacionar(n);
				bool ieMarcouOIgual = a.TrocouComNpcEm > 0;
				double ieReservaPveDoIgual = IeEncherOPve(a);
				_ultimoAtaque.Remove((n.Id, a.Id));
				AfirmarGn("12q. (o pedido 308) ...E VOLTA A ENCHER INTEIRA DEPOIS DE UMA TROCA COM UM NPC IGUAL QUE REVIDOU",
						  ieNoIgualQueRevida.Acertou && ieMarcouOIgual && IePerto(ieReservaPveDoIgual, 5 * iePorSegundoPve),
						  $"marcou {ieMarcouOIgual}; guardou {ieReservaPveDoIgual:0.###}, esperado {5 * iePorSegundoPve:0.###}");

				// ---- o que sai ANTES do inimigo nao muda: do mesmo IP (os dois clientes crus vem do 127.0.0.1) continua zero, fraco e letal
				// (a aula do Whis e do Bills, a outra saida de antes, e medida na `--billsteste`)
				MesmoIpNaBancadaDeTeste = true;
				b.Combate.Letal = true;
				a.Ficha.expressedBP = 1_000;
				b.Ficha.expressedBP = 500;
				_ultimoAtaque[(a.Id, b.Id)] = _ultimoAtaque[(b.Id, a.Id)] = NowMs();
				double ieMesmoIp = FatorDaLuta(a, b), ieMesmoIpApanhando = FatorDaLuta(a, b, quemGanha: b);
				MesmoIpNaBancadaDeTeste = false;
				b.Combate.Letal = false;
				AfirmarGn("12r. (o pedido 308) DO MESMO IP CONTINUA NAO RENDENDO NADA, com o inimigo fraco e no letal -- o fator do inimigo vem depois",
						  ieMesmoIp == 0 && ieMesmoIpApanhando == 0, $"batendo {ieMesmoIp}, apanhando {ieMesmoIpApanhando}");

				// ---- o contra-exemplo: o jogo de antes, com o inimigo fora da conta
				GainKnobs.InimigoNaoContaDeTeste = true;
				try
				{
					SocoMedido ieDeAntes = IeSocoNo(ieSaco, 500);
					AfirmarGn("12s. (defeito injetado -- o inimigo nao conta, o jogo de antes do pedido 308) o soco no NPC com metade do poder rende o igual",
							  ieDeAntes.Acertou && IePerto(ieDeAntes.Ganho, ieSacoIgual.Ganho) && !IePerto(ieDeAntes.Ganho, 0.55 * ieSacoIgual.Ganho),
							  $"x{IeRazao(ieDeAntes.Ganho, ieSacoIgual.Ganho):0.####}; {ieDeAntes}");
				}
				finally { GainKnobs.InimigoNaoContaDeTeste = false; }

				// ---------------------------------------------------------------- 14. o bonus de inimigo mais forte so com o poder inteiro
				// (2026-12-07, o pedido 309) O dono: *"2x bonus seria somente quando o inimigo e mais forte q o seu 100% e vc esta em 100%"* -- e
				// depois: *"Deixa ate 90% contar so por precaucao"*. O gap (`Fighter.FightGainMult`) so vale com o PODER INTEIRO
				// (`PoderEmUso.ComOPoderInteiro`: de pe, sem sumir e com a barra em 90% ou mais) e e o do inimigo sobre o 100% de quem ganha
				// (`PoderEmUso.SemABarra`); fora dele quem ganha fica so com a perda da barra (`PoderEmUso.FatorDaTroca`). A regra le o ESTADO de quem
				// ganha: cada regua poe em A a barra, o relaxado ou o `isconcealed` de verdade, e o expresso que ele teria (o 100% de A e 1.000). Roda
				// antes da 13, porque a 13b (o golpe levado de um NPC no letal) e a ultima medida da bancada. O acerto de ki fica de fora: o
				// `Blast_Gain` tem janela e sorteio proprios, e o multiplicador que ele recebe e a mesma chamada do `FightGainMult` que o soco faz.
				GD.Print("[ganho] -- 14) O BONUS DE INIMIGO MAIS FORTE SO COM O PODER INTEIRO: de pe, sem sumir, a barra em 90% ou mais (dono, 2026-12-07) --");
				// O ESTADO DO PODER DE A, e a perda da barra que a producao (`PoderEmUso.FatorDaTroca`) da a ele; e a volta ao poder inteiro
				double PiPorOEstado(double piBarra, bool piRelaxado = false, bool piEscondido = false)
				{
					a.Ficha.powerMod = piBarra;
					a.Ficha.relaxado = piRelaxado;
					a.Ficha.isconcealed = piEscondido;
					return PoderEmUso.FatorDaTroca(a.Ficha);
				}
				void PiPoderInteiro()
				{
					a.Ficha.powerMod = 1;
					a.Ficha.relaxado = false;
					a.Ficha.isconcealed = false;
				}
				// O SOCO DE A COM O ESTADO DADO, expressando `piMeu`, no saco forjado da familia 12 expressando `piDele`: o soco e a perda da barra
				(SocoMedido Soco, double Barra) PiSocoNo(double piBarra, bool piRelaxado, bool piEscondido, double piMeu, double piDele)
				{
					double piFatorDaBarra = PiPorOEstado(piBarra, piRelaxado, piEscondido);
					Vec2 piCanto = ieSaco.Pos;
					try { return (SocoEm(a, ieSaco, expressoDoAlvo: piDele, expressoDeQuemBate: piMeu), piFatorDaBarra); }
					finally
					{
						ieSaco.Pos = piCanto;
						ieSaco.Ficha.KO = false;
						PiPoderInteiro();
					}
				}

				// ---- a regua: o soco de A, com o poder inteiro, no saco do mesmo poder expresso
				SocoMedido piIgual = PiSocoNo(1, false, false, 1_000, 1_000).Soco;
				double piUnidade = piIgual.Ganho, piDobro = Math.Min(2, GainKnobs.FightGainCap);
				AfirmarGn("14. (montagem) o soco de A com o poder inteiro no saco do mesmo poder expresso acerta e rende -- a regua das razoes da familia 14",
						  piIgual.Acertou && piUnidade > 0 && IeExato(piIgual.Mult, 1), piIgual.ToString());

				// ---- com o poder inteiro o bonus continua
				SocoMedido piNoDobro = PiSocoNo(1, false, false, 1_000, 2_000).Soco;
				AfirmarGn("14a. (o pedido 309) COM O PODER INTEIRO O BONUS CONTINUA -- o soco num NPC que expressa o dobro do seu poder rende 2x o soco nele igual",
						  piNoDobro.Acertou && IeExato(piNoDobro.Mult, piDobro) && IePerto(piNoDobro.Ganho, piDobro * piUnidade),
						  $"x{IeRazao(piNoDobro.Ganho, piUnidade):0.####}; {piNoDobro}");

				// ---- a barra abaixo de 90%: sem o bonus, contra quem quer que seja -- so a perda da barra
				(SocoMedido piMetade, double piBarraMetade) = PiSocoNo(0.5, false, false, 500, 1_000);
				AfirmarGn("14b. (o pedido 309) A BARRA EM 50% CONTRA UM NPC COM O DOBRO DO SEU PODER EM USO RENDE SO A PERDA DA BARRA -- 0,6212x, e nao 1,2424x",
						  piMetade.Acertou && IeExato(piMetade.Mult, 1) && IePerto(piMetade.Ganho, piBarraMetade * piUnidade),
						  $"x{IeRazao(piMetade.Ganho, piUnidade):0.####} (a barra so, {piBarraMetade:0.####}); {piMetade}");
				(SocoMedido piMetadeNoForte, double piBarraNoForte) = PiSocoNo(0.5, false, false, 500, 2_000);
				AfirmarGn("14c. (o pedido 309) ...E CONTRA UM NPC 2x MAIS FORTE QUE O SEU 100% TAMBEM -- o bonus pede o inimigo mais forte E voce em 100%",
						  piMetadeNoForte.Acertou && IeExato(piMetadeNoForte.Mult, 1) && IePerto(piMetadeNoForte.Ganho, piBarraNoForte * piUnidade),
						  $"x{IeRazao(piMetadeNoForte.Ganho, piUnidade):0.####} (a barra so, {piBarraNoForte:0.####}); {piMetadeNoForte}");

				// ---- a faixa de 90% a 100% (a emenda do dono): o bonus vale, e e o do inimigo sobre o seu 100%
				(SocoMedido piNoventa, double piBarraNoventa) = PiSocoNo(0.9, false, false, 900, 2_000);
				AfirmarGn("14d. (o pedido 309) A BARRA EM 90% AINDA CONTA COMO 100% -- contra um NPC 2x mais forte que o seu 100%, o bonus de 2x vezes a perda da barra",
						  piNoventa.Acertou && IeExato(piNoventa.Mult, piDobro) && IePerto(piNoventa.Ganho, piDobro * piBarraNoventa * piUnidade),
						  $"x{IeRazao(piNoventa.Ganho, piUnidade):0.####} (esperado {piDobro * piBarraNoventa:0.####}); {piNoventa}");
				(SocoMedido piOitentaENove, double piBarraOitentaENove) = PiSocoNo(0.89, false, false, 890, 2_000);
				AfirmarGn("14d2. (o pedido 309) A BARRA EM 89% JA NAO CONTA -- contra o mesmo NPC, 2x mais forte que o seu 100%, rende so a perda da barra",
						  piOitentaENove.Acertou && IeExato(piOitentaENove.Mult, 1) && IePerto(piOitentaENove.Ganho, piBarraOitentaENove * piUnidade),
						  $"x{IeRazao(piOitentaENove.Ganho, piUnidade):0.####} (a barra so, {piBarraOitentaENove:0.####}); {piOitentaENove}");
				(SocoMedido piNoventaNoIgual, double piBarraNoventaNoIgual) = PiSocoNo(0.9, false, false, 900, 1_000);
				AfirmarGn("14d3. (o pedido 309) A FAIXA NAO VIRA ATALHO -- a barra em 90% contra um NPC igual ao seu 100% rende so a barra, 0,9242x e nao 1,027x",
						  piNoventaNoIgual.Acertou && IeExato(piNoventaNoIgual.Mult, 1) && IePerto(piNoventaNoIgual.Ganho, piBarraNoventaNoIgual * piUnidade),
						  $"x{IeRazao(piNoventaNoIgual.Ganho, piUnidade):0.####} (a barra so, {piBarraNoventaNoIgual:0.####}); {piNoventaNoIgual}");

				// ---- relaxado e escondido nao sao barra: sem o bonus
				(SocoMedido piSocoRelaxado, double piBarraRelaxado) = PiSocoNo(1, true, false, 5, 2_000);
				AfirmarGn("14e. (o pedido 309) RELAXADO NAO HA BONUS -- com 5 de poder expresso, o soco num NPC com o dobro do seu 100% rende 0,25x, e nao 0,5x",
						  piSocoRelaxado.Acertou && IeExato(piSocoRelaxado.Mult, 1) && IePerto(piSocoRelaxado.Ganho, piBarraRelaxado * piUnidade),
						  $"x{IeRazao(piSocoRelaxado.Ganho, piUnidade):0.####} (a barra so, {piBarraRelaxado:0.####}); {piSocoRelaxado}");
				(SocoMedido piSocoEscondido, double piBarraEscondido) = PiSocoNo(1, false, true, 5, 2_000);
				AfirmarGn("14f. (o pedido 309) ESCONDIDO POR TECNICA NAO HA BONUS -- com o `isconcealed` (5 expressos), o soco num NPC com o dobro do seu 100% rende 1x",
						  piSocoEscondido.Acertou && IeExato(piSocoEscondido.Mult, 1) && IePerto(piSocoEscondido.Ganho, piBarraEscondido * piUnidade),
						  $"x{IeRazao(piSocoEscondido.Ganho, piUnidade):0.####} (a barra so, {piBarraEscondido:0.####}); {piSocoEscondido}");

				// ---- quem APANHA com a barra baixa de um inimigo mais forte que o 100% dele (o ganho de quem apanha, pelo `quemGanha`). O
				// `GanhoDeQuemApanha` poe A em 1.000 expressos: com a barra em 80% o 100% dele e 1.250, e o NPC bate com 2.000 (1,6x o 100%). A curado
				// antes (as familias anteriores bateram nele) e depois (o golpe de quem expressa o dobro dele pode tirar um membro)
				a.Combate.Curar();
				ServerPlayer piBatedor = IeForjado("BatedorMaisForte");
				double piApanhaInteiro = IeApanhaDe(piBatedor, 1_000);
				double piBarraApanha = PiPorOEstado(0.8), piApanhaContido;
				try { piApanhaContido = IeApanhaDe(piBatedor, 2_000); }
				finally { PiPoderInteiro(); }
				AfirmarGn("14g. (o pedido 309) QUEM APANHA COM A BARRA EM 80% DE UM NPC MAIS FORTE QUE O SEU 100% GANHA SO A PERDA DA BARRA -- sem o gap",
						  piApanhaInteiro > 0 && IePerto(piApanhaContido, piBarraApanha * piApanhaInteiro),
						  $"inteiro, dele igual {piApanhaInteiro:0.##########}; a 80%, dele a 1,6x o 100% {piApanhaContido:0.##########} "
						  + $"(x{IeRazao(piApanhaContido, piApanhaInteiro):0.####}, a barra so {piBarraApanha:0.####})");
				a.Combate.Curar();   // o golpe de 2.000 da 14g pode ter levado um membro de A: a 14h mede o soco dele

				// ---- a troca: A com a barra em 50% (500 expressos; o 100% dele e 1.000) batendo em B, com o poder inteiro, expressando 2.000 -- o
				// dobro do 100% de A: A sem o gap; e B, com o poder inteiro (1.000 quando ele bate: o padrao do `SocoEm`), batendo em A a 500, como
				// estava (o corte do fraco)
				double piBarraTroca = PiPorOEstado(0.5);
				SocoMedido piANoB, piBNoA;
				try
				{
					_ultimoAtaque[(b.Id, a.Id)] = NowMs();   // B atacou A ha um instante: a troca esta viva
					piANoB = SocoEm(a, b, expressoDoAlvo: 2_000, expressoDeQuemBate: 500);
					_ultimoAtaque[(a.Id, b.Id)] = NowMs();   // e A atacou B: o soco de B tambem esta na troca
					piBNoA = SocoEm(b, a, expressoDoAlvo: 500);
				}
				finally { PiPoderInteiro(); }
				AfirmarGn("14h. (o pedido 309) NA TROCA A BARRA EM 50% CONTRA UM JOGADOR COM O DOBRO DO SEU 100% RENDE A TROCA VEZES A BARRA -- sem o gap",
						  piANoB.Acertou && IeExato(piANoB.Mult, 1) && IePerto(piANoB.Ganho, GainKnobs.GanhoDaTrocaPvp * piBarraTroca * piUnidade),
						  $"x{IeRazao(piANoB.Ganho, piUnidade):0.####} o soco num igual (esperado {GainKnobs.GanhoDaTrocaPvp * piBarraTroca:0.####}); {piANoB}");
				AfirmarGn("14h2. (o pedido 309) ...E O OUTRO, COM O PODER INTEIRO, FICA COMO ESTAVA -- B batendo em A, que expressa metade dele, rende a troca x 0,55",
						  piBNoA.Acertou && IePerto(piBNoA.Ganho, GainKnobs.GanhoDaTrocaPvp * IeCurva(0.5) * ieUnidadeB),
						  $"x{IeRazao(piBNoA.Ganho, ieUnidadeB):0.####} o soco num NPC igual; {piBNoA}");
				a.Combate.Curar();   // o soco de B na 14h bateu em A: a 13 mede socos dele

				// ---- o alcance: o bonus do mestre (pela razao dos BP base) e o piso do colega nao pedem o poder inteiro -- A com a barra em 50%
				// (500 expressos; o 100% dele e 1.000) contra um corpo do mesmo BP base expressando 2.000, pela funcao de producao com o bit de cada um
				PorBp(a, bp);
				PorBp(ieSaco, bp);
				PiPorOEstado(0.5);
				a.Ficha.expressedBP = 500;
				ieSaco.Ficha.expressedBP = 2_000;
				double piComOMestre = a.Ficha.FightGainMult(ieSaco.Ficha, ehMeuMestre: true);
				double piComOColega = a.Ficha.FightGainMult(ieSaco.Ficha, ehColegaDeMestre: true);
				PiPoderInteiro();
				a.Ficha.expressedBP = 1_000;
				AfirmarGn("14j. (o pedido 309) O BONUS DO MESTRE NAO PEDE O PODER INTEIRO -- o aluno com a barra em 50% no mestre do mesmo BP base fica com o piso dele",
						  IeExato(piComOMestre, GainKnobs.MasterGainMin), $"x{piComOMestre:0.####} (o piso {GainKnobs.MasterGainMin:0.##})");
				AfirmarGn("14j2. (o pedido 309) ...NEM O DO COLEGA DE MESTRE -- com a barra em 50%, contra um colega com o dobro do seu 100%, o piso de 1,5",
						  IeExato(piComOColega, GainKnobs.ColegaDeMestreGain), $"x{piComOColega:0.####} (o piso {GainKnobs.ColegaDeMestreGain:0.##})");

				// ---- a varredura (o principio do dono, *"ao abaixar o poder, os ganhos caem pq n estar em 100% diminui os ganhos"*): a barra de 1% a
				// 100%, e inimigos a 10%, 50%, 100%, 150% e 300% do 100% de A, pela funcao de producao -- o bonus e o do inimigo sobre o 100% (de 1 a
				// 2x) com a barra em 90% ou mais, e 1 abaixo: segurar o poder nunca rende mais que a perda da barra
				string piRelato = "";
				int piMedidas = 0, piForaDaRegra = 0;
				foreach (double piInimigo in new double[] { 0.1, 0.5, 1, 1.5, 3 })
				{
					for (int piPorcento = 1; piPorcento <= 100; piPorcento++)
					{
						double piBarraK = piPorcento / 100.0;
						PiPorOEstado(piBarraK);
						a.Ficha.expressedBP = 1_000 * piBarraK;
						ieSaco.Ficha.expressedBP = 1_000 * piInimigo;
						double piMultK = a.Ficha.FightGainMult(ieSaco.Ficha);
						double piEsperadoK = piPorcento >= 90 ? Math.Clamp(piInimigo, 1, piDobro) : 1;
						piMedidas++;
						if (IeExato(piMultK, piEsperadoK)) continue;
						if (piForaDaRegra++ < 4)
							piRelato += $"barra {piPorcento}%, inimigo a {piInimigo * 100:0}%: x{piMultK:0.####} (esperado {piEsperadoK:0.####}); ";
					}
				}
				PiPoderInteiro();
				a.Ficha.expressedBP = 1_000;
				AfirmarGn("14k. (o pedido 309) SEGURAR O PODER NUNCA RENDE MAIS -- a barra de 1% a 100% contra inimigos a 10%, 50%, 100%, 150% e 300% do seu 100%, "
						  + "o bonus so com a barra em 90% ou mais, e pelo seu 100%",
						  piMedidas == 500 && piForaDaRegra == 0, $"{piMedidas} medidas, {piForaDaRegra} fora da regra; {piRelato}");

				// ---------------------------------------------------------------- 13. o inimigo no letal
				// (2026-12-07, o pedido 308) O dono: *"seria bom ter um estagio acima, ao qual caso o inimigo estaja no modo lethal de combate ou seja
				// uma batalha de vida ou morte, os ganhos devem aumentar bastante, entao boss fight q os npcs estao no lethal, pvp com players no lethal
				// etc, seriam os maiores ganhos de pve e pvp respectivamente"*. So o letal do INIMIGO conta; a regua e o mesmo corpo fora do letal.
				GD.Print("[ganho] -- 13) O INIMIGO NO LETAL RENDE O DOBRO: o golpe dado, o levado, a troca e as reservas (dono, 2026-12-07) --");
				ServerPlayer ieLetal = IeForjado("NpcNoLetal");
				SocoMedido ieForaDoLetal = IeSocoNo(ieLetal, 1_000);
				ieLetal.Combate.Letal = true;
				SocoMedido ieNoLetal = IeSocoNo(ieLetal, 1_000);
				ieLetal.Combate.Letal = false;
				AfirmarGn("13a. (o pedido 308) O SOCO NUM NPC NO LETAL RENDE O DOBRO DO SOCO NELE FORA DO LETAL -- o mesmo NPC, do mesmo poder",
						  ieForaDoLetal.Acertou && ieNoLetal.Acertou && ieForaDoLetal.Ganho > 0
						  && IePerto(ieNoLetal.Ganho, GainKnobs.GanhoContraInimigoLetal * ieForaDoLetal.Ganho),
						  $"x{IeRazao(ieNoLetal.Ganho, ieForaDoLetal.Ganho):0.####}; fora {ieForaDoLetal} | no letal {ieNoLetal}");

				// ---- a troca: A no letal e B fora dele -- B dobra, A nao
				a.Combate.Letal = true;
				_ultimoAtaque[(a.Id, b.Id)] = NowMs();   // A atacou B ha um instante: o soco de B esta na troca
				SocoMedido ieBNoALetal = SocoEm(b, a);
				AfirmarGn("13c. (o pedido 308) NA TROCA QUEM BATE NUM JOGADOR NO LETAL RENDE O DOBRO DA TROCA -- B fora do letal batendo em A no letal, 4x o NPC igual",
						  ieBNoALetal.Acertou && IePerto(ieBNoALetal.Ganho, GainKnobs.GanhoDaTrocaPvp * GainKnobs.GanhoContraInimigoLetal * ieUnidadeB),
						  $"x{IeRazao(ieBNoALetal.Ganho, ieUnidadeB):0.####} o soco num NPC igual; {ieBNoALetal}");
				_ultimoAtaque[(b.Id, a.Id)] = NowMs();   // e B atacou A: a troca vale pros dois lados
				a.Ficha.expressedBP = b.Ficha.expressedBP = ieLetal.Ficha.expressedBP = 1_000;
				double ieDeABatendo = FatorDaLuta(a, b), ieDeAApanhando = FatorDaLuta(b, a, quemGanha: a), ieDeANoNpc = FatorDaLuta(a, ieLetal);
				a.Combate.Letal = false;
				AfirmarGn("13d. (o pedido 308) O LETAL DE QUEM GANHA NAO CONTA -- A no letal, batendo e apanhando de B, fica com a troca de sempre, e num NPC, 1",
						  IeExato(ieDeABatendo, GainKnobs.GanhoDaTrocaPvp) && IeExato(ieDeAApanhando, GainKnobs.GanhoDaTrocaPvp) && IeExato(ieDeANoNpc, 1),
						  $"batendo {ieDeABatendo}, apanhando {ieDeAApanhando}, no NPC {ieDeANoNpc}");

				// ---- o fraco e o letal juntos
				ServerPlayer ieFracoNoLetal = IeForjado("FracoNoLetal");
				SocoMedido ieFracoNoLetalIgual = IeSocoNo(ieFracoNoLetal, 1_000);
				ieFracoNoLetal.Combate.Letal = true;
				SocoMedido ieFracoNoLetalMinusculo = IeSocoNo(ieFracoNoLetal, 10);
				ieFracoNoLetal.Combate.Letal = false;
				AfirmarGn("13e. (o pedido 308) O FRACO E O LETAL SE MULTIPLICAM -- o soco num NPC no letal com 1% do seu poder rende 0,1 x 2 do nele igual fora do letal",
						  ieFracoNoLetalIgual.Ganho > 0 && ieFracoNoLetalMinusculo.Acertou
						  && IePerto(ieFracoNoLetalMinusculo.Ganho, 0.1 * GainKnobs.GanhoContraInimigoLetal * ieFracoNoLetalIgual.Ganho),
						  $"x{IeRazao(ieFracoNoLetalMinusculo.Ganho, ieFracoNoLetalIgual.Ganho):0.####}; {ieFracoNoLetalMinusculo}");

				// ---- as reservas contra o inimigo no letal
				b.Combate.Letal = true;
				_ultimoAtaque[(b.Id, a.Id)] = NowMs();   // B atacou A ha um instante: a troca esta viva
				SocoMedido ieANoBLetal = SocoEm(a, b);
				double ieReservaContraOLetal = IeEncherOPvp(a);
				b.Combate.Letal = false;
				AfirmarGn("13f. (o pedido 308) A RESERVA DO PvP ENCHE EM DOBRO CONTRA UM JOGADOR NO LETAL -- A, depois de bater em B no letal na troca",
						  ieANoBLetal.Acertou && IePerto(ieReservaContraOLetal, 5 * iePorSegundoPvp * GainKnobs.GanhoContraInimigoLetal),
						  $"guardou {ieReservaContraOLetal:0.###}, esperado {5 * iePorSegundoPvp * GainKnobs.GanhoContraInimigoLetal:0.###}; {ieANoBLetal}");
				ieLetal.Combate.Letal = true;
				a.TrocouComNpcEm = 0;
				_ultimoAtaque[(ieLetal.Id, a.Id)] = NowMs();   // o NPC no letal atacou A ha um instante
				SocoMedido ieNoNpcLetalQueRevida = IeSocoNo(ieLetal, 1_000);
				bool ieMarcouOLetal = a.TrocouComNpcEm > 0;
				double ieReservaPveDoLetal = IeEncherOPve(a);
				ieLetal.Combate.Letal = false;
				AfirmarGn("13g. (o pedido 308) A RESERVA DO PvE ENCHE EM DOBRO CONTRA UM NPC NO LETAL QUE REVIDOU -- o chefe no letal e o maior ganho do PvE",
						  ieNoNpcLetalQueRevida.Acertou && ieMarcouOLetal && IePerto(ieReservaPveDoLetal, 5 * iePorSegundoPve * GainKnobs.GanhoContraInimigoLetal),
						  $"marcou {ieMarcouOLetal}; guardou {ieReservaPveDoLetal:0.###}, esperado {5 * iePorSegundoPve * GainKnobs.GanhoContraInimigoLetal:0.###}");

				// ---- o NPC que ganha continua com 1 contra o jogador no letal
				a.Combate.Letal = true;
				a.Ficha.expressedBP = ieNpcQueGanha.Ficha.expressedBP = 1_000;
				double ieNpcContraOLetal = FatorDaLuta(ieNpcQueGanha, a), ieNpcApanhandoDoLetal = FatorDaLuta(a, ieNpcQueGanha, quemGanha: ieNpcQueGanha);
				a.Combate.Letal = false;
				AfirmarGn("13h. (o pedido 308) O NPC QUE GANHA CONTINUA COM 1 CONTRA UM JOGADOR NO LETAL -- batendo e apanhando dele",
						  ieNpcContraOLetal == 1 && ieNpcApanhandoDoLetal == 1, $"batendo {ieNpcContraOLetal}, apanhando {ieNpcApanhandoDoLetal}");

				// ---- (2026-12-08, o pedido 322) O MORTO NAO LEVA O DOBRO DO LETAL -- o dono: "o bonus de lutar contra alguem no lethal deve ser desativado caso o pe
				// rsonagem esteja morto, pq tao abusando disso e virou meio q um meta". Pelo funil de todo golpe (`FatorDaLuta`), como a 13d: A morto e A vivo, na
				// mesma montagem (B e o NPC no letal, as trocas vivas), e o fator que cada reserva leva. A volta viva e fora do letal no fim.
				bool ieMortoAntes = a.Ficha.dead;
				try
				{
					b.Combate.Letal = ieLetal.Combate.Letal = true;
					a.Ficha.expressedBP = b.Ficha.expressedBP = ieLetal.Ficha.expressedBP = 1_000;
					_ultimoAtaque[(a.Id, b.Id)] = _ultimoAtaque[(b.Id, a.Id)] = _ultimoAtaque[(ieLetal.Id, a.Id)] = NowMs();
					a.Ficha.dead = false;
					double ieVivoNoNpc = FatorDaLuta(a, ieLetal), ieVivoBatendo = FatorDaLuta(a, b), ieVivoApanhando = FatorDaLuta(b, a, quemGanha: a);
					a.Ficha.dead = true;
					double ieMortoNoNpc = FatorDaLuta(a, ieLetal);
					double ieFatorPveDoMorto = a.FatorDoInimigoNoPve;
					double ieMortoBatendo = FatorDaLuta(a, b);
					double ieFatorPvpDoMorto = a.FatorDoInimigoNoPvp;
					double ieMortoApanhando = FatorDaLuta(b, a, quemGanha: a);
					double ieDobroDaTroca = GainKnobs.GanhoDaTrocaPvp * GainKnobs.GanhoContraInimigoLetal;
					AfirmarGn("13i. (o pedido 322) O MORTO NAO LEVA O DOBRO DO LETAL -- A morto: no NPC no letal 1, e batendo e apanhando de B no letal, "
							  + "a troca de sempre",
							  IeExato(ieMortoNoNpc, 1) && IeExato(ieMortoBatendo, GainKnobs.GanhoDaTrocaPvp)
							  && IeExato(ieMortoApanhando, GainKnobs.GanhoDaTrocaPvp),
							  $"morto: no NPC {ieMortoNoNpc}, batendo {ieMortoBatendo}, apanhando {ieMortoApanhando}");
					AfirmarGn("13j. (o pedido 322) ...E VIVO, NA MESMA MONTAGEM, ELE LEVA O DOBRO -- a regua da 13i",
							  IeExato(ieVivoNoNpc, GainKnobs.GanhoContraInimigoLetal) && IeExato(ieVivoBatendo, ieDobroDaTroca)
							  && IeExato(ieVivoApanhando, ieDobroDaTroca),
							  $"vivo: no NPC {ieVivoNoNpc}, batendo {ieVivoBatendo}, apanhando {ieVivoApanhando}");
					AfirmarGn("13k. (o pedido 322) ...E AS RESERVAS DO MORTO ENCHEM SEM O DOBRO -- o fator gravado na troca com B e com o NPC no letal e 1",
							  IeExato(ieFatorPvpDoMorto, 1) && IeExato(ieFatorPveDoMorto, 1),
							  $"PvP {ieFatorPvpDoMorto}, PvE {ieFatorPveDoMorto}");
					ieLetal.Ficha.expressedBP = 500;
					double ieMortoNoFraco = FatorDaLuta(a, ieLetal);
					ieLetal.Ficha.expressedBP = 1_000;
					AfirmarGn("13l. (o pedido 322) O FRACO CONTINUA VALENDO PRO MORTO -- o NPC no letal com metade do poder de A morto rende 0,55, "
							  + "e nao 1,1",
							  IeExato(ieMortoNoFraco, IeCurva(0.5)), $"no NPC fraco {ieMortoNoFraco} (a curva a 50%: {IeCurva(0.5)})");
					b.Combate.Letal = false;
					a.Combate.Letal = true;
					double ieVivoNoMortoLetal = FatorDaLuta(b, a);
					AfirmarGn("13m. (o pedido 322) O VIVO QUE BATE NUM MORTO NO LETAL CONTINUA COM O DOBRO -- o pedido e do morto que ganha",
							  IeExato(ieVivoNoMortoLetal, ieDobroDaTroca), $"B vivo batendo em A morto no letal: {ieVivoNoMortoLetal}");
				}
				finally
				{
					a.Ficha.dead = ieMortoAntes;
					a.Combate.Letal = b.Combate.Letal = ieLetal.Combate.Letal = false;
					a.FatorDoInimigoNoPvp = a.FatorDoInimigoNoPve = b.FatorDoInimigoNoPvp = 1;
				}

				// ---- o golpe que A LEVA de um NPC no letal: a ULTIMA medida, com A curado antes -- o golpe letal pode decepar ou matar, e o
				// corpo de A vem apanhando desde a familia 1 (nada o cura); um A sem braco ou morto estragaria as reguas que viessem depois
				a.Combate.Curar();
				ServerPlayer ieLetalQueBate = IeForjado("NpcNoLetalQueBate");
				double ieApanhaForaDoLetal = IeApanhaDe(ieLetalQueBate, 1_000);
				ieLetalQueBate.Combate.Letal = true;
				double ieApanhaDoLetal = IeApanhaDe(ieLetalQueBate, 1_000);
				ieLetalQueBate.Combate.Letal = false;
				AfirmarGn("13b. (o pedido 308) QUEM APANHA DE UM NPC NO LETAL GANHA O DOBRO DO QUE GANHA APANHANDO DELE FORA DO LETAL -- o golpe que encosta",
						  ieApanhaForaDoLetal > 0 && IePerto(ieApanhaDoLetal, GainKnobs.GanhoContraInimigoLetal * ieApanhaForaDoLetal),
						  $"fora {ieApanhaForaDoLetal:0.##########}, no letal {ieApanhaDoLetal:0.##########} (x{IeRazao(ieApanhaDoLetal, ieApanhaForaDoLetal):0.####})");
			}
			finally
			{
				GainKnobs.InimigoNaoContaDeTeste = false;
				MesmoIpNaBancadaDeTeste = false;
				if (ieLeao != null)
				{
					_animais.Remove(ieLeao.Id);
					if (_players.ContainsKey(ieLeao.Id)) RemoverNpc(ieLeao);
				}
				foreach (ServerPlayer x in ieForjados)
				{
					_ultimoAtaque.Remove((x.Id, a.Id));
					_ultimoAtaque.Remove((a.Id, x.Id));
					if (_players.ContainsKey(x.Id)) RemoverNpc(x);
				}
				_ultimoAtaque.Remove((a.Id, b.Id));
				_ultimoAtaque.Remove((b.Id, a.Id));
				foreach (ServerPlayer p in new[] { a, b })
				{
					p.Ficha.powerMod = 1;
					p.Ficha.relaxado = false;
					p.Ficha.isconcealed = false;   // (2026-12-07, o pedido 309) a 14f esconde A
					p.Knockback = true;
					p.Combate.Letal = false;
					p.ReservaDoPve = p.ReservaDaLuta = 0;
					p.TrocouComNpcEm = p.ReservaDoPvePagaEm = 0;
					p.TrocouEm = p.ReservaPagaEm = p.GolpeNaTrocaEm = 0;
					p.FatorDoInimigoNoPvp = p.FatorDoInimigoNoPve = 1;
				}
				PorBp(a, bp);
				PorBp(b, bp);
			}
			TreinoComDoisClientes417(a, b);
		}
		catch (Exception e)
		{
			AfirmarGn("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			GainKnobs.SocoNoArRendeDeTeste = GainKnobs.KiRendeNoDisparoDeTeste = GainKnobs.PvpSemTrocaDeTeste = false;
			GainKnobs.GravidadeNaoMultiplicaDeTeste = false;
			GainKnobs.PveSemReservaDeTeste = GainKnobs.ReservaDoPveNoRitmoDoPvpDeTeste = false;
			GainKnobs.InimigoNaoContaDeTeste = false;   // (2026-12-07, o pedido 308) o defeito da familia 12
			MesmoIpNaBancadaDeTeste = false;            // ...e a regra do mesmo IP, que a 12r liga um instante
			CorteDaSagaNaBancadaDeTeste = false;
			Fighter.PotencialSemBancoDeTeste = false;
			SessaoSemMediaDeTeste = false;
			LimparTudoDaBancada();
			mesa.Fecha();
			ApagarContasDaBancadaDeGanho();
			_ganhoRodando = false;
			GD.Print($"[ganho] ================ {_gnOk} OK, {_gnFalhou} FALHA(S) ================");
		}
	}

	/// <summary>O que um soco de bancada rendeu, se ele saiu, se chegou no alvo, e o estado de quem bateu (pro relato).</summary>
	private readonly record struct SocoMedido(double Ganho, double Mult, bool Saiu, bool Acertou, string Estado)
	{
		public override string ToString() => $"saiu {Saiu}, acertou {Acertou}, ganho {Ganho:0.##########} (x{Mult:0.##}); {Estado}";
	}

	private static string EstadoDeQuemMede(ServerPlayer q) =>
		$"teto {q.Ficha.relBPmax / Math.Max(q.Ficha.BP, 1):0.###}x o BP, KO {q.Ficha.KO}, atordoado {q.Combate.Stun:0.##}, voo {q.TiquesDeVoo}, zona x{q.Ficha.zoneGainMult:0.##}";

	/// <summary>
	/// O estado de quem bate, como o da `GanhoDeUmSoco`: o BP dado, o vigor cheio, e nada que carregue de uma medida pra
	/// outra -- nem o atordoamento e o voo de um golpe que ele levou antes, que no jogo passariam com os tiques (a
	/// bancada roda tudo num quadro so).
	/// </summary>
	private static void PrepararParaMedir(ServerPlayer quem, double bp)
	{
		quem.Combate.Stun = 0;
		quem.TiquesDeVoo = 0;
		quem.Ficha.stamina = quem.Ficha.maxstamina;
		PorBp(quem, bp);
		quem.Ficha.expressedBP = 1_000;
		quem.Ficha.hiddenpotential = 0;
		quem.Ficha.tmp_activ_gains = 0;
		quem.Ficha.aquecimento = quem.Ficha.aquecidoAte = 0;   // (2026-12-10, o pedido 364) a barra e o prazo do aquecido: nenhuma medida herda os de outra
		quem.Ficha.BPBuffer = 0;
		quem.Combate.Recarga = 0;
		quem.AtaqueAte = 0;
		quem.UltimoAlvo = 0;
		quem.Ficha.Ki = quem.Ficha.MaxKi;
		quem.Altitude = 0;
	}

	/// <summary>Um soco de producao sem ninguem na frente (no ar, ou numa parede): o BP que rendeu, e se o soco saiu.</summary>
	private (double Ganho, bool Saiu) GanhoDoSocoSemAlvo(ServerPlayer quem, Vec2 onde, Facing rumo, double bp)
	{
		PrepararParaMedir(quem, bp);
		quem.Pos = onde;
		quem.Facing = rumo;
		Atacar(quem, Protocol.Golpe.Leve);
		return (quem.Ficha.BP - bp, quem.Combate.Recarga > 0);
	}

	/// <summary>
	/// QUEM APANHA: `quemBate` soca `quemApanha` ate um golpe ENCOSTAR (o corpo dele muda), no maximo 30 vezes -- o
	/// esquivo e o aparo nao contam. Devolve se encostou e o BP que `quemApanha` ganhou com esse golpe. (2026-12-07, o pedido 308) Quem apanha
	/// expressa 1.000; quem bate, <paramref name="expressoDeQuemBate"/> (o mesmo 1.000, se nao vier) -- o inimigo de quem apanha na familia 12.
	/// </summary>
	private (bool Encostou, double Ganho) GanhoDeQuemApanha(ServerPlayer quemBate, ServerPlayer quemApanha, Vec2 onde, double bp,
															double expressoDeQuemBate = 1_000)
	{
		for (int i = 0; i < 30; i++)
		{
			quemBate.AlvoId = quemApanha.AlvoId = 0;
			PrepararParaMedir(quemBate, bp);
			quemBate.Ficha.expressedBP = expressoDeQuemBate;
			PrepararParaMedir(quemApanha, bp);
			quemApanha.Combate.Guardar(false);
			quemBate.Pos = onde;
			Encostar(quemBate, quemApanha, tiles: 1.0);
			Dictionary<string, double[]> antes = FotografarCorpo(quemApanha.Combate);
			Atacar(quemBate, Protocol.Golpe.Leve);
			if (!MesmosMembrosDeTeste(antes, FotografarCorpo(quemApanha.Combate))) return (true, quemApanha.Ficha.BP - bp);
		}
		return (false, 0);
	}

	/// <summary>O que um tiro de bancada deixou: o BP no disparo e no fim, como acabou, e o pacote do gesto.</summary>
	private readonly record struct TiroMedido(bool Saiu, bool Morreu, FimDeProjetil Fim, double NoDisparo, double NoFim, int Pendentes, double Fator)
	{
		public override string ToString() =>
			$"saiu {Saiu}, acabou {(Morreu ? Fim.ToString() : "VIVO")}; BP no disparo +{NoDisparo:0.##########}, no fim +{NoFim:0.##########}; pacote: {Pendentes} pendente(s), peso {Fator:0.##}";
	}

	/// <summary>
	/// UMA BOLA DE KI DE PRODUCAO (`BasicBlast`, o verbo do botao), voando pelos tiques de producao ate acabar. Cada tiro
	/// e um gesto proprio: no jogo eles caem em quadros diferentes, e a bancada, que roda tudo num quadro so, fecha o
	/// pacote do gesto anterior antes de atirar.
	/// </summary>
	private TiroMedido UmTiro(ServerPlayer quem, Vec2 onde, Facing rumo, double bp, bool manterMarca = false)
	{
		int marca = quem.AlvoId;
		PrepararParaMedir(quem, bp);
		quem.AlvoId = manterMarca ? marca : 0;
		quem.Pos = onde;
		quem.Facing = rumo;
		_blastPronto.Remove(quem.Id);
		_gestoDeKi.Remove(quem.Id);
		List<Projetil> lista = ProjeteisDaZona(quem.Zone.Hash);
		int antes = lista.Count;
		BasicBlast(quem);
		double noDisparo = quem.Ficha.BP - bp;
		Projetil? tiro = lista.Count > antes ? lista[^1] : null;
		if (tiro == null || tiro.Dono != quem.Id) return new TiroMedido(false, false, FimDeProjetil.Nenhum, noDisparo, noDisparo, 0, 0);
		for (int i = 0; i < 600 && tiro.Vivo; i++) TickDosProjeteis(Protocol.TickSeconds);
		_pacoteDoTiro.TryGetValue(tiro, out PacoteDeKi? pacote);
		return new TiroMedido(true, !tiro.Vivo, tiro.Fim, noDisparo, quem.Ficha.BP - bp, pacote?.Ganhos.Count ?? -1, pacote?.Fator ?? -1);
	}

	/// <summary>Uma celula de parede que o punho alcanca, com chao livre ao sul: o ponto de onde socar (ou atirar) olhando pro norte.</summary>
	private static Vec2? DeFrenteProMuro(ZoneCollision mapa)
	{
		const int t = ZoneCollision.TileSize;
		for (int y = 10; y < 240; y++)
			for (int x = 10; x < 240; x++)
				if (ClasseDeAgua.SocoAlcanca(mapa, x, y) && !mapa.Indestrutivel(x, y) && !mapa.NaBorda(x, y)
					&& !mapa.BlockedCell(x, y + 1) && !mapa.EhAgua(x, y + 1) && !mapa.NaBorda(x, y + 1))
					return new Vec2(x * t + t / 2f, (y + 1) * t + t / 2f);
		return null;
	}

	/// <summary>Apaga os arquivos das contas da bancada: conta reaproveitada traria o personagem de ontem.</summary>
	// (2026-12-16, o pedido 407) A saga foi vencida pelo mesmo caminho da familia 11. Usar fichas descartaveis.
	private void TestarRitmoDeTreino407(ServerPlayer p, ServerPlayer npc)
	{
		const double um = Jandirus.Core.Forms.Catalogo.PortaSsj1, dois = Jandirus.Core.Forms.Catalogo.PortaSsj2;
		const double tres = Jandirus.Core.Forms.Catalogo.PortaSsj3, quatro = Jandirus.Core.Forms.Catalogo.PortaSsj4;
		static Fighter Novo(double bp, string classe = "Normal")
		{
			var f = new Fighter { Race = "Saiyan", Class = classe, BP = bp, relBPmax = 1e12, hiddenpotential = 0 };
			f.IniciarRitmoDeTreino(nascimento: true);
			return f;
		}
		static bool Igual(double x, double y) => Math.Abs(x - y) < 1e-6;
		Fighter lendario = Novo(100, "Legendary");
		double taxa = lendario.GanhoDeAtividade(100);
		AfirmarGn("BP407.2. o Lendario segue a curva propria apos Vegeta", CorteDaSaga.DepoisDeVegeta && Igual(taxa, 2.3908015397517052 * 0.51), $"{taxa}");

		Fighter f = Novo(um - 4);
		f.BP += f.GanhoDeAtividade(1000);
		double banco = f.hiddenpotential, zenkai = f.zenkaiGuardado;
		for (int i = 0; i < 40; i++) f.BP += f.GanhoDeAtividade(1000);
		AfirmarGn("BP407.3. travou a um BP da porta e so o pago encheu os bancos",
			f.BP == um - 1 && banco > 0 && banco <= 1.2 + 1e-9 && zenkai > 0 && zenkai <= 0.45 + 1e-9
			&& banco == f.hiddenpotential && zenkai == f.zenkaiGuardado, $"{f.BP}, {banco}, {zenkai}");
		var estado = (p.Ficha, p.TrocouEm, p.TrocouComNpcEm);
		try
		{
			p.Ficha = f;
			p.TrocouEm = p.TrocouComNpcEm = 0;
			ContarOPasseDeTreino(p);
			ContarOPasseDeTreino(p);
			f.FlightGain();
			ContarOPasseDeTreino(p);
			double passou = f.segundosDeTreino;
			p.TrocouEm = NowMs() + 60_000;
			ContarOPasseDeTreino(p);
			bool ignorouOFuturo = Igual(f.segundosDeTreino, passou);
			p.TrocouEm = NowMs();
			ContarOPasseDeTreino(p);
			AfirmarGn("BP407.4. uma rajada rende um tique e a pausa entre trocas tambem conta, o ocio e o voo parado nao",
				ignorouOFuturo && Igual(passou, 0.2) && Igual(f.segundosDeTreino, 0.4), $"{passou}, {f.segundosDeTreino}");
		}
		finally { (p.Ficha, p.TrocouEm, p.TrocouComNpcEm) = estado; }

		Fighter corrida = Novo(um - 1);
		bool segurou = true, avancou = true;
		foreach (double porta in new[] { um, dois, tres, quatro })
		{
			corrida.BP = porta - 1;
			corrida.ContarTreino((porta == um ? 24 : 32) * 3600 - 0.2);
			segurou &= corrida.GanhoDeAtividade(1000) == 0 && Igual(corrida.SegundosAteLiberarTreino, 0.2);
			corrida.ContarTreino(0.2);
			corrida.BP += corrida.GanhoDeAtividade(1000);
			avancou &= corrida.BP >= porta;
		}
		AfirmarGn("BP407.5. vinte e quatro horas e depois trinta e duas por porta, sem sobras", segurou && avancou, $"{segurou}, {avancou}");
		AfirmarGn("BP407.6. o quarto fator continua no topo sem inserir outra porta", Igual(corrida.GanhoDeAtividade(100), 103.87776754521152)
			&& corrida.SegundosAteLiberarTreino == 0, $"{corrida.BP}");

		Fighter sala = Novo(30e6);
		ZoneKey lugar = ZoneKey.Premade(SalaDoTempo.Zona);
		SalaDoTempo.AplicarRitmo(sala, lugar);
		double metade = (dois - um) / 2;
		double pago = sala.GanhoDeAtividade(metade);
		sala.BP += pago;
		sala.ContarTreino(3600);
		SalaDoTempo.AplicarRitmo(sala, lugar, sessaoValendo: false);
		AfirmarGn("BP407.7. meia faixa na Sala abate 16 h uma vez e a sessao expirada volta ao fator externo",
			pago == metade && Igual(sala.SegundosAteLiberarTreino, 16 * 3600) && Igual(sala.GanhoDeAtividade(100), 53.3856106305254 * 0.58),
			$"{pago}, {sala.SegundosAteLiberarTreino}");
		SalaDoTempo.AplicarRitmo(sala, lugar);
		sala.BP += sala.GanhoDeAtividade(dois - sala.BP);
		SalaDoTempo.AplicarRitmo(sala, lugar, sessaoValendo: false);
		AfirmarGn("BP407.8. a Sala atravessa a porta e fora dela a etapa seguinte pede suas proprias 32 h",
			Igual(sala.BP, dois) && Igual(sala.SegundosAteLiberarTreino, 32 * 3600) && Igual(sala.GanhoDeAtividade(100), 98.1066578340997 * 0.64),
			$"{sala.BP}, {sala.SegundosAteLiberarTreino}");

		var antigo = new Fighter { BP = um / 2 };
		antigo.IniciarRitmoDeTreino();
		double entrada = antigo.segundosDeTreino;
		antigo.ContarTreino(17);
		var op = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
		string json = System.Text.Json.JsonSerializer.Serialize(antigo, op);
		var volta = System.Text.Json.JsonSerializer.Deserialize<Fighter>(json, op)!;
		volta.IniciarRitmoDeTreino();
		volta.IniciarRitmoDeTreino();
		AfirmarGn("BP407.9. um save antigo recebe a fracao vencida uma vez e o relogio sobrevive ao relog sem somar tempo offline",
			entrada == 12 * 3600 && antigo.segundosDeTreino == entrada + 17 && volta.segundosDeTreino == entrada + 17
			&& volta.BP == um / 2 && volta.etapaDeTreino == 0, $"{volta.BP}, {entrada}, {antigo.segundosDeTreino}, {volta.segundosDeTreino}");
		// (2026-12-16, o pedido 416) Conferir o pagamento de cada etapa e o retorno ao perfil integral aos 5 bilhoes.
		double[] bp416 = [100, um, dois, tres, quatro];
		double[] esperado416 = [4.213745399715937 * 0.51, 53.3856106305254 * 0.58, 98.1066578340997 * 0.64, 103.87776754521152 * 0.65, 103.87776754521152];
		bool taxas416 = true, relogios416 = true;
		for (int i = 0; i < bp416.Length; i++)
		{
			var ficha416 = Novo(bp416[i]);
			double total416 = (i == 0 ? 24 : i == 4 ? 0 : 32) * 3600;
			ficha416.ContarTreino(900);
			double pago416 = ficha416.GanhoDeAtividade(100);
			taxas416 &= Igual(pago416, esperado416[i]);
			relogios416 &= ficha416.SegundosAteLiberarTreino == Math.Max(0, total416 - 900);
		}
		AfirmarGn("BP416.1. taxas de treino nas quatro etapas e perfil integral no topo", taxas416);
		AfirmarGn("BP416.3. o ganho menor nao reduz o tempo creditado", relogios416);
		Fighter nascimento = Novo(2e6);
		Fighter humano = Novo(3e9);
		humano.Race = "Human";
		humano.relBPmax = humano.BP + 23;
		AfirmarGn("BP407.10. nascer acima de uma porta nao inventa horas e o multiplicador tardio respeita o teto pessoal",
			nascimento.BP == 2e6 && nascimento.SegundosAteLiberarTreino == 32 * 3600 && humano.GanhoDeAtividade(4) == 23);
		AfirmarGn("BP416.2. perfil humano recebe o ajuste de 14 por cento e respeita seu teto pessoal",
			Igual(humano.GanhoDeAtividade(1), 16.195079198290113 * 0.65 * 1.14)
			&& Igual(humano.GanhoDeAtividade(2), Math.Min(23, 2 * 16.195079198290113 * 0.65 * 1.14)));
		Fighter semDono = new() { Race = "Human", Class = "Normal", BP = um - 1, relBPmax = 1e8 };
		Fighter travado = Novo(100);
		travado.NeoTuffle = true;
		ContarOPasseDeTreino(npc);
		AfirmarGn("BP407.11. sem curva na ficha de NPC e sem abrir ganho pro Neo Tuffle",
			semDono.GanhoDeAtividade(100) == 100 && travado.GanhoDeAtividade(100) == 0 && travado.hiddenpotential == 0);
	}

	private void ApagarContasDaBancadaDeGanho()
	{
		if (_store == null) return;
		foreach (string conta in ContasDaBancadaDeGanho)
			try
			{
				string caminho = System.IO.Path.Combine(_store.Pasta, conta + ".json");
				if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
			}
			catch (Exception e) { GD.PushWarning($"[ganho] nao apaguei '{conta}': {e.Message}"); }
	}
}
