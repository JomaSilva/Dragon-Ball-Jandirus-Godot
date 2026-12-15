using Godot;
using Jandirus.Core.Items;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--gravmetateste` -- O PESO, A GRAVIDADE E O GANHO (dono, 2026-10-23): *"faça com q morto sofra dano de peso e gravidade, isso
/// virou meta do jogo, porem pra compensar suba o bp gain em 10x (tinha dividido por 20 antes entao agr seria so dividido por 2) , alem
/// disso o buff de bp do aclimado deveria ser no maximo 25% quando vc tem 500x gravidade masterizada e nao 100% , ta mt op"* e *"usar pesos
/// acima de 8x seu limite corporal, vc nem conseguiria treinar assim n valendo a pena a usar pesos mt mt mt altos"*.
///
/// Um cliente cru entra pela porta (o aviso de esmagamento, a recusa do treino e a ficha lenta sao de JOGADOR), e cada familia mede pela
/// porta de PRODUCAO -- o `PowerLevel`, o `Treinar` de 5 Hz, o `DefinirAtividade` do pacote, o `TickDoEsmagamento` de 1 Hz e o pacote da
/// ficha lenta --, com o contra-exemplo de cada regra:
///   A. A ACLIMATACAO TEM TETO: +25% com 500x dominada, a mesma curva abaixo (10x +3,4%, 100x +13,7%), nada a mais acima do teto, a
///      penalidade intacta. Contra: `StatCurves.AclimatacaoDoDmDeTeste` (a do DM, +96,6% a 500x).
///   P. PESO DEMAIS NAO TREINA: acima de 8x o limite do corpo o T, a meditacao, a luta e o ki nao rendem; o pedido de treinar (e o de
///      meditar) e recusado com o aviso, e o treino em curso cai; o painel diz 0x; o resto do peso fica (o `weight`, a prisao, o
///      esmagamento); a regra do peso so conta o peso (a gravidade tem a dela, a familia G). Contra: `GainKnobs.PesoDemaisTreinaDeTeste`.
///   G. (2026-10-27) GRAVIDADE DEMAIS NAO TREINA (o pedido 117: *"faça com q a gravidade assim como o peso, se ela for mt acima da sua
///      maestria (4x) vc n consegue nem treinar nela"*): sem peso, a 4x da maestria tudo rende e a 5x nada (o T, a meditacao, a luta, o
///      ki); o painel diz 0x, o pedido e recusado com o aviso da gravidade, o treino em curso cai, e a maestria do chao continua subindo.
///      Contra: os binarios do ciclo (`ag/gravtreino`).
///   M. O MORTO SENTE O CHAO: o fantasma no Inferno (10x), numa ilha do Outro Mundo (10x), o do passe entre os vivos (Vegeta, 10x) e o
///      morto com peso sao prensados e feridos, com o aviso; o corpo em farrapos se desfaz e acorda na mesa do Enma; o cadaver dos 2 s
///      fica de fora, e quem ficou com o corpo continua como no DM; e a maestria sobe no Inferno (a saida). Contra:
///      `MortoSemPesoDeTeste` (o `!dead || KeepsBody` do DM).
///   X. (2026-10-28, o pedido 143) OS DEGRAUS DA GRAVIDADE: a 3x a maestria o corpo cai no quinto segundo e, caido la, morre; acima de 5x o
///      nocaute e na hora e o corpo morre no quinto segundo; a gravidade MATA quem regenera (o Majin, o Yardrat); a maestria sobe 3x mais
///      devagar (de 10x pra cima, desde o pedido 311); e o login poda quem tinha mais de 50x pra 50x, uma vez. Contra:
///      `GravidadePoupaQuemRegeneraDeTeste` e os binarios do ciclo.
///   Y. (2026-10-28, o pedido 146) O TETO DA MAESTRIA: o passe de ficha e o soco param a maestria em 300x num chao de 500x, a maquina
///      continua indo a 500x, e a 500x quem domina o teto e esmagado (perde vida, de pe). Contra: os binarios do ciclo (`ag/maestria300`).
///   Z. (2026-12-07, o pedido 311) O NOVATO DA GRAVIDADE (*"Faca com q ganho de maestria de gravidade seja bem mais rapido quando for
///      masterizar ate gravidade 10x, acima de 10x fica a velocidade lenta atual, e tb caso o jogador n tenha 10x masterizada ele n sofra
///      tanto dano ao entrar nela"*): abaixo de 10x de maestria ela sobe 10x mais depressa (o passe e o soco), o passo que cruza 10x volta
///      ao lento, e de 10x pra cima nada muda; o jogador num chao de ate 10x toma no maximo 0,25 * (1 - maestria/gravidade) por segundo,
///      sem o nocaute na hora, e o parado em 10x desde 1x domina 10x em 486 s sem cair; o peso, o NPC e o chao acima de 10x ficam como
///      estavam; o chao de ate 10x e o total (planeta mais maquina); caido, a gravidade ainda mata quem domina pouco; o aviso diz que o
///      corpo se acostuma e que ferido ele nao aguenta, tambem em ingles. Contra: os binarios do ciclo.
/// O ganho x10 (`GainKnobs.BPTick`) e da `--ganhoteste` (familia 5), que mede o soco de producao contra a taxa do DM.
///
///     Godot --headless --path . --server --port 10910 --gravmetateste
/// </summary>
public sealed partial class GameServer
{
	private const string ContaDaBancadaGravMeta = "bancada_gravmeta";

	private bool _gmRodando, _gmJaRodou;
	private int _gmOk, _gmFalhou;

	private void AfirmarGm(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _gmOk++; GD.Print($"[gravmeta]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _gmFalhou++; GD.PrintErr($"[gravmeta]   FALHA {nome}   [{detalhe}]"); }
	}

	public void RodarBancadaGravMeta(int porta)
	{
		if (_gmRodando || _gmJaRodou) return;
		_gmRodando = _gmJaRodou = true;
		_gmOk = _gmFalhou = 0;
		_pjProximoCorredor = 8;
		_pjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDeProjetil);
		GD.Print("[gravmeta] ================ O PESO, A GRAVIDADE E O GANHO (dono, 2026-10-23) ================");

		var cli = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, cli);
		ServerPlayer? pl = null;
		double maestriaGuardada = 1;
		try
		{
			pl = mesa.EntraNoMundo(cli, ContaDaBancadaGravMeta, "Pesado");
			AfirmarGm("(montagem) o cliente entra pela porta e e jogador; a Terra tem mapa",
					  pl != null && EhJogador(pl) && _pjMapa != null);
			if (pl == null || _pjMapa == null) return;
			if (pl.Zone.Hash != ZonaDaBancadaDeProjetil.Hash) MoveToZone(pl.Id, ZonaDaBancadaDeProjetil, PontoDeNascimento(ZonaDaBancadaDeProjetil));
			maestriaGuardada = pl.Ficha.GravMastered;

			AAclimatacaoTemTetoGm(pl);
			OPesoDemaisNaoTreinaGm(pl);
			AGravidadeDemaisNaoTreinaGm(pl);   // (2026-10-27) o pedido 117
			OMortoSenteOChaoGm(pl);
			OsDegrausDaGravidadeGm(pl);   // (2026-10-28) o pedido 143
			OTetoDaMaestriaGm(pl);        // (2026-10-28) o pedido 146
			ONovatoDaGravidadeGm(pl);     // (2026-12-07) o pedido 311
		}
		catch (Exception e)
		{
			AfirmarGm("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			StatCurves.AclimatacaoDoDmDeTeste = false;
			GainKnobs.PesoDemaisTreinaDeTeste = false;
			MortoSemPesoDeTeste = false;
			GravidadePoupaQuemRegeneraDeTeste = false;
			if (pl != null)
			{
				// o corpo volta vivo, inteiro e sem peso pra Terra -- a saida pela porta grava o save, e a bancada apaga a conta logo abaixo
				pl.Combate.Reviver();
				pl.Ficha.KeepsBody = false;
				pl.Ficha.passe_do_enma_ate = 0;
				pl.MorteJaViajou = false;
				pl.Ficha.Weighted = 0;
				pl.Ficha.pesoVestido = "";
				pl.Ficha.train = pl.Ficha.med = false;
				pl.Ficha.GravMastered = maestriaGuardada;
				if (pl.Zone.Hash != ZonaDaBancadaDeProjetil.Hash) MoveToZone(pl.Id, ZonaDaBancadaDeProjetil, PontoDeNascimento(ZonaDaBancadaDeProjetil));
			}
			LimparTudoDaBancada();
			mesa.Fecha();
			if (_store != null)
				try
				{
					string caminho = System.IO.Path.Combine(_store.Pasta, ContaDaBancadaGravMeta + ".json");
					if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
				}
				catch (Exception e) { GD.PushWarning($"[gravmeta] nao apaguei '{ContaDaBancadaGravMeta}': {e.Message}"); }
			_gmRodando = false;
			GD.Print($"[gravmeta] ================ {_gmOk} OK, {_gmFalhou} FALHA(S) ================");
		}
	}

	/// <summary>
	/// O CORPO VIVO E PARADO NA TERRA, pronto pra medir: o BP dado, o teto pessoal fora da conta (o `UPMod` da `--ganhoteste`), sem briga,
	/// sem atividade, sem peso, o tanque e o folego cheios.
	/// </summary>
	private void PalcoGm(ServerPlayer pl, double bp = 1_000_000)
	{
		Fighter f = pl.Ficha;
		if (f.dead) pl.Combate.Reviver();
		pl.Combate.Curar();
		if (pl.Zone.Hash != ZonaDaBancadaDeProjetil.Hash) MoveToZone(pl.Id, ZonaDaBancadaDeProjetil, PontoDeNascimento(ZonaDaBancadaDeProjetil));
		pl.Combate.LutandoDeVerdade = pl.Combate.EmCombate = pl.Combate.BrigandoComAlguem = 0;
		f.IsInFight = false;
		f.train = f.med = false;
		DefinirAtividade(pl, Protocol.Activity.Parado);
		f.BP = bp;
		f.UPMod = 1e6;
		f.hiddenpotential = 0;
		f.BPBuffer = 0;
		f.Gaintimer = 0;
		f.tmp_activ_gains = 0;
		f.aquecimento = f.aquecidoAte = 0;   // (2026-12-10, o pedido 364) a barra e o prazo do aquecido: nenhuma medida herda os de outra
		f.bp_milestone_mult = 1;
		f.Planetgrav = 1;
		f.gravmult = 0;
		f.GravMastered = 1;
		f.zoneGainMult = 1;
		f.Tick(agoraMs: NowMs());
		f.Ki = f.MaxKi;
		f.stamina = f.maxstamina;
		f.Statify();
		f.PowerLevel(agoraMs: NowMs());
	}

	/// <summary>A ficha lenta que sairia agora pra este corpo (o pacote de producao, pela escuta): a linha "Aclimatado" e o ganho do painel.</summary>
	private (float Aclimatacao, float GanhoDeTreino)? FichaLentaGm(ServerPlayer pl)
	{
		var ouvidos = new List<Protocol.AtributosState>();
		List<Protocol.AtributosState>? antes = EscutaDeAtributos;
		EscutaDeAtributos = ouvidos;
		try { pl.SigAtributos = ""; MandarAtributos(pl); }
		finally { EscutaDeAtributos = antes; }
		return ouvidos.Count > 0 ? (ouvidos[^1].Aclimatacao, ouvidos[^1].GanhoDeTreino) : null;
	}

	// =====================================================================
	// A) A ACLIMATACAO TEM TETO
	// =====================================================================
	private void AAclimatacaoTemTetoGm(ServerPlayer pl)
	{
		GD.Print("[gravmeta] -- A) a aclimatacao: no maximo +25% com 500x dominada, a mesma curva abaixo, nada a mais acima do teto --");
		PalcoGm(pl, 1_000);
		Fighter f = pl.Ficha;

		// O PODER DE QUEM DOMINA `maestria` NUM CHAO DE `chao` -- pelo `PowerLevel` de producao (o `gravFelt` que soma na base)
		(double Bonus, double Expresso) Dominando(double maestria, double chao = 1)
		{
			f.Planetgrav = chao;
			f.gravmult = 0;
			f.GravMastered = maestria;
			f.Statify();
			f.PowerLevel(agoraMs: NowMs());
			return (f.gravBuff, f.expressedBP);
		}

		var a500 = Dominando(500);
		var noFio = FichaLentaGm(pl);
		AfirmarGm("A1. **NO MAXIMO +25% COM 500x DOMINADA** (*\"deveria ser no maximo 25% quando vc tem 500x gravidade masterizada e nao 100%\"*): "
				  + "o `gravFelt` de quem domina 500x num chao de 1x e 1,25 -- e o pacote da aba de Formas leva o mesmo",
				  Math.Abs(a500.Bonus - 1.25) < 1e-9 && noFio is { } fio && Math.Abs(fio.Aclimatacao - 1.25f) < 1e-4,
				  $"gravBuff {a500.Bonus:0.######}; no fio {noFio?.Aclimatacao:0.####}");

		double a10 = Dominando(10).Bonus, a100 = Dominando(100).Bonus;
		AfirmarGm("A2. **A MESMA CURVA ABAIXO DO TETO** -- a do DM (`ln(maestria/gravidade)^2`), so o divisor mudou: 10x +3,4%, 100x +13,7% (eram +5,3% e +53%), "
				  + "e 100x rende quatro vezes o que rende 10x, como no DM",
				  Math.Abs(a10 - 1.0343) < 5e-4 && Math.Abs(a100 - 1.1372) < 5e-4 && Math.Abs((a100 - 1) / (a10 - 1) - 4) < 1e-6,
				  $"10x {(a10 - 1) * 100:0.###}%; 100x {(a100 - 1) * 100:0.###}%; razao {(a100 - 1) / (a10 - 1):0.######}");

		double a501 = Dominando(501).Bonus, a1000 = Dominando(1000).Bonus, a1000em2 = Dominando(1000, 2).Bonus;
		AfirmarGm("A3. **ACIMA DO TETO NAO CRESCE**: o planeta mais a maquina chegam a ~501x (e o nativo de um mundo pesado nasce dominando-o) -- 501x e 1000x dominados "
				  + "num chao de 1x dao os mesmos +25%; e 1000x num chao de 2x (a razao 500) tambem",
				  Math.Abs(a501 - 1.25) < 1e-9 && Math.Abs(a1000 - 1.25) < 1e-9 && Math.Abs(a1000em2 - 1.25) < 1e-9,
				  $"501x {a501:0.######}; 1000x {a1000:0.######}; 1000x em 2x {a1000em2:0.######}");

		double semDominar = Dominando(1).Expresso, dominando500 = Dominando(500).Expresso;
		AfirmarGm("A4. **E PODER DE VERDADE**: o mesmo corpo, com o mesmo BP, expressa 1,25x dominando 500x (o bonus soma na base, `AdditiveBoost`)",
				  semDominar > 0 && Math.Abs(dominando500 / semDominar - 1.25) < 0.003,
				  $"sem dominar {semDominar:N0}; dominando 500x {dominando500:N0} ({dominando500 / Math.Max(semDominar, 1):0.####}x)");

		double penalidade = Dominando(1, 10).Bonus;
		double daPenalidade = 1 / (Math.Pow(Math.Log(10), 1.6) / 10 + 1);
		AfirmarGm("A5. a PENALIDADE (dominar menos que o chao) nao mudou: 1x num chao de 10x continua o `1/((-ln(g))^1.6/10+1)` do DM",
				  Math.Abs(penalidade - daPenalidade) < 1e-9, $"{penalidade:0.######} contra {daPenalidade:0.######}");

		StatCurves.AclimatacaoDoDmDeTeste = true;
		double dm500, dm1000;
		try { dm500 = Dominando(500).Bonus; dm1000 = Dominando(1000).Bonus; }
		finally { StatCurves.AclimatacaoDoDmDeTeste = false; }
		AfirmarGm("A6. (defeito injetado: a aclimatacao do DM, o jogo de antes) 500x dominada rende +96,6% e 1000x passa disso -- as reguas A1 e A3 REPROVAM",
				  Math.Abs(dm500 - 1.25) > 0.5 && dm1000 > dm500 + 0.1, $"500x {(dm500 - 1) * 100:0.#}%; 1000x {(dm1000 - 1) * 100:0.#}%");

		f.GravMastered = 1;
		f.Statify();
		f.PowerLevel(agoraMs: NowMs());
	}

	// =====================================================================
	// P) PESO DEMAIS NAO TREINA
	// =====================================================================
	private void OPesoDemaisNaoTreinaGm(ServerPlayer pl)
	{
		GD.Print("[gravmeta] -- P) peso acima de 8x o limite do corpo: o treino nao rende, o pedido e recusado, o painel diz 0x, o resto do peso fica --");
		PalcoGm(pl);
		Fighter f = pl.Ficha;
		// UM PESO QUE VAI A 20x O LIMITE DO CORPO num chao de 1x: a porcentagem do verbo vira a razao dividida por 5 (37% = 7,4x, 43% = 8,6x,
		// 100% = 20x). Os maximos se compram (`PesoDeTreino`): o verbo de ajustar nao tem teto de corpo.
		string pesos = PesoDeTreino.IdDe(f.weight_cap_hw * 20, "");
		pl.Mochila.Guardar(pesos);
		const string Abaixo = "37", Acima = "43", Muito = "100";

		// VESTE pelo verbo de producao (o "ajustar" da mochila, que ja roda o tique inteiro da ficha) e devolve o que o servidor disse
		List<string> Vestir(string pct)
		{
			List<string> disse = Ouvir(() => AjustarPeso(pl, pesos, pct));
			f.stamina = f.maxstamina;
			f.Ki = f.MaxKi;
			f.Statify();
			f.PowerLevel(agoraMs: NowMs());
			f.WeightTick();
			return disse;
		}

		// O QUE CADA ATIVIDADE DO CORE RENDE (BP, Ki base e folego maximo), chamada direto -- a regra mora nela, e o NPC e a tecnica que
		// treinam nao passam pelo pedido do jogador
		(double Bp, double Ki, double Folego) Rende(Action atividade)
		{
			f.BPBuffer = 0;
			f.Gaintimer = 0;
			f.tmp_activ_gains = 0;
			f.aquecimento = f.aquecidoAte = 0;   // (2026-12-10, o pedido 364) a barra e o prazo do aquecido: nenhuma medida herda os de outra
			f.minuteshot = false;
			double bp0 = f.BP, ki0 = f.baseKi, st0 = f.maxstamina;
			for (int i = 0; i < 20; i++) atividade();
			return (f.BP - bp0, f.baseKi - ki0, f.maxstamina - st0);
		}
		var treino = new Random(7);
		(double Bp, double Ki, double Folego) T() => Rende(() => f.TrainGain(treino, 3));
		(double Bp, double Ki, double Folego) Med() => Rende(() => f.MedGain(treino));
		(double Bp, double Ki, double Folego) Luta() => Rende(() => f.AttackGain(treino));
		(double Bp, double Ki, double Folego) Ki() => Rende(() => f.BlastGain(treino, 1, ignoreMinuteshot: true));

		List<string> vestiuAbaixo = Vestir(Abaixo);
		double razaoAbaixo = f.weight_ratio;
		var tAbaixo = T();
		var medAbaixo = Med();
		var lutaAbaixo = Luta();
		var kiAbaixo = Ki();
		double painelAbaixo = f.MultiplicadorDeGanho();
		AfirmarGm("(montagem) a 7,4x o limite do corpo (abaixo dos 8x) o peso rende no teto (8x) -- o T, a meditacao, a luta e o ki pagam, e o painel diz 8x vezes o vigor",
				  Math.Abs(razaoAbaixo - 7.4) < 0.05 && f.weight == 8 && tAbaixo.Bp > 0 && medAbaixo.Bp > 0 && lutaAbaixo.Bp > 0 && kiAbaixo.Bp > 0
				  && Math.Abs(painelAbaixo - 8 * f.StamBPGainMod) < 1e-6,
				  $"razao {razaoAbaixo:0.###}; weight {f.weight}; T +{tAbaixo.Bp:0.###}, med +{medAbaixo.Bp:0.###}, luta +{lutaAbaixo.Bp:0.###}, "
				  + $"ki +{kiAbaixo.Bp:0.###}; painel {painelAbaixo:0.###}x");

		List<string> vestiuAcima = Vestir(Acima);
		double razaoAcima = f.weight_ratio;
		AfirmarGm("P0. **O AVISO AO VESTIR**: a 8,6x a frase de vestir diz que NADA rende (passa de 8x o que o corpo aguenta) -- e a 7,4x ela continua "
				  + "dizendo os 8x de ganho",
				  vestiuAcima.Any(s => s.Contains("e NADA de ganho no treino") && s.Contains("passa de 8x"))
				  && vestiuAbaixo.Any(s => s.Contains("e 8x de ganho no treino")) && !vestiuAbaixo.Any(s => s.Contains("NADA de ganho")),
				  $"a 8,6x: \"{string.Join(" | ", vestiuAcima)}\"; a 7,4x: \"{string.Join(" | ", vestiuAbaixo)}\"");
		var tAcima = T();
		var medAcima = Med();
		var lutaAcima = Luta();
		var kiAcima = Ki();
		AfirmarGm("P1. **A 8,6x O LIMITE DO CORPO O T NAO RENDE NADA** (*\"usar pesos acima de 8x seu limite corporal, vc nem conseguiria treinar assim\"*): nem BP, nem Ki, nem folego",
				  Math.Abs(razaoAcima - 8.6) < 0.05 && tAcima.Bp == 0 && tAcima.Ki == 0 && tAcima.Folego == 0,
				  $"razao {razaoAcima:0.###}; BP +{tAcima.Bp}, Ki +{tAcima.Ki}, folego +{tAcima.Folego}");
		AfirmarGm("P2. ...nem a MEDITACAO", medAcima.Bp == 0 && medAcima.Ki == 0, $"BP +{medAcima.Bp}, Ki +{medAcima.Ki}");
		AfirmarGm("P3. ...nem a LUTA (o soco e o golpe que se leva)", lutaAcima.Bp == 0 && lutaAcima.Folego == 0, $"BP +{lutaAcima.Bp}, folego +{lutaAcima.Folego}");
		AfirmarGm("P4. ...nem o KI (o tiro que acerta)", kiAcima.Bp == 0 && kiAcima.Ki == 0, $"BP +{kiAcima.Bp}, Ki +{kiAcima.Ki}");

		double painelAcima = f.MultiplicadorDeGanho();
		var fio = FichaLentaGm(pl);
		AfirmarGm("P5. **O PAINEL DIZ 0x**: o ganho do treino que a ficha lenta leva (a linha \"Ganho de BP\") e zero com o peso acima de 8x",
				  painelAcima == 0 && fio is { } lento && lento.GanhoDeTreino == 0, $"painel {painelAcima}; no fio {fio?.GanhoDeTreino}");

		// O PEDIDO DE PRODUCAO (o `C2S.Activity`, pelo `DefinirAtividade`): recusado, com o aviso, e o corpo fica parado
		List<string> pedidoT = Ouvir(() => DefinirAtividade(pl, Protocol.Activity.Treinando));
		bool treinaDepoisDoPedido = f.train;
		List<string> pedidoMed = Ouvir(() => DefinirAtividade(pl, Protocol.Activity.Meditando));
		bool meditaDepoisDoPedido = f.med;
		AfirmarGm("P6. **O PEDIDO DE TREINAR E RECUSADO, COM O AVISO** -- e o de meditar tambem: o corpo fica parado e o jogador le por que",
				  !treinaDepoisDoPedido && !meditaDepoisDoPedido
				  && pedidoT.Any(s => s.Contains("com esse peso você não consegue treinar") && s.Contains("8x"))
				  && pedidoMed.Any(s => s.Contains("com esse peso você não consegue meditar")),
				  $"treina {treinaDepoisDoPedido}, medita {meditaDepoisDoPedido}; disse \"{string.Join(" | ", pedidoT.Concat(pedidoMed))}\"");

		// O TREINO EM CURSO: comeca a 7,4x (aceito, e rende pelo `Treinar` de producao), o peso sobe a 8,6x, e o passe seguinte o derruba
		Vestir(Abaixo);
		DefinirAtividade(pl, Protocol.Activity.Treinando);
		bool comecou = f.train;
		double bpAntes = f.BP;
		for (int i = 0; i < 10; i++) { f.stamina = f.maxstamina; Treinar(pl); }
		double rendeuEmCurso = f.BP - bpAntes;
		Vestir(Acima);
		bpAntes = f.BP;
		List<string> caiu = Ouvir(() => Treinar(pl));
		double rendeuNoPasseQueCaiu = f.BP - bpAntes;
		AfirmarGm("P7. **O TREINO EM CURSO CAI QUANDO O PESO PASSA DE 8x**: a 7,4x o `Treinar` de producao rende; vestido mais, o passe seguinte derruba o "
				  + "treino com o aviso, sem render nada",
				  comecou && rendeuEmCurso > 0 && !f.train && rendeuNoPasseQueCaiu == 0
				  && caiu.Any(s => s.Contains("o peso passou de 8x o que o seu corpo aguenta") && s.Contains("você para de treinar")),
				  $"comecou {comecou}, rendeu +{rendeuEmCurso:0.###}; depois treina {f.train}, +{rendeuNoPasseQueCaiu}; disse \"{string.Join(" | ", caiu)}\"");
		DefinirAtividade(pl, Protocol.Activity.Parado);

		// O RESTO DO PESO FICA, a 20x: o `weight` no teto (ele divide o poder e cobra o vigor do treino), a prisao e o esmagamento pelo peso
		Vestir(Muito);
		AfirmarGm("P8. **O RESTO DO PESO FICA** (o dono so falou do treino): a 20x o `weight` continua 8 (o divisor do poder, `deBuff` 1/64), o corpo "
				  + "continua preso no chao e esmagado PELO PESO",
				  Math.Abs(f.weight_ratio - 20) < 0.1 && f.weight == 8 && f.BPrestriction == 8 && Math.Abs(f.deBuff - 1.0 / 64) < 1e-9
				  && PrensadoPelaGravidade(pl) && EsmagadoAgora(pl) && Esmagamento.PorPeso(f),
				  $"razao {f.weight_ratio:0.##}; weight {f.weight}; deBuff {f.deBuff:0.#####}; preso {PrensadoPelaGravidade(pl)}; esmagado {EsmagadoAgora(pl)}");

		// A REGRA DO PESO SO CONTA O PESO: 20x de gravidade dominando 1x (a razao 20 pela gravidade, nao pelo peso). Ate 2026-10-27 isso
		// continuava sendo treino; desde o pedido 117 quem o barra e a GRAVIDADE (a familia G), e nao o peso.
		Vestir("0");
		f.Planetgrav = 20;
		f.WeightTick();
		var tNaGravidade = T();
		AfirmarGm("P9. **O PESO SO CONTA O PESO**: 20x de gravidade sem peso nenhum nao e PESO demais (a razao do peso e zero) -- quem barra o T "
				  + "ali e a gravidade (a familia G, desde 2026-10-27)",
				  !f.PesoDemaisPraTreinar() && f.GravidadeDemaisPraTreinar() && Esmagamento.Razao(f) >= 20 && tNaGravidade.Bp == 0,
				  $"razao do esmagamento {Esmagamento.Razao(f):0.#}; do peso {f.weight_ratio}; T +{tNaGravidade.Bp:0.###}");
		f.Planetgrav = 1;

		// O CONTRA-EXEMPLO: o peso demais volta a render (o jogo de antes)
		GainKnobs.PesoDemaisTreinaDeTeste = true;
		(double Bp, double Ki, double Folego) tDeAntes;
		double painelDeAntes;
		List<string> vestiuDeAntes, pedidoDeAntes;
		bool treinaDeAntes;
		try
		{
			vestiuDeAntes = Vestir(Muito);
			tDeAntes = T();
			painelDeAntes = f.MultiplicadorDeGanho();
			pedidoDeAntes = Ouvir(() => DefinirAtividade(pl, Protocol.Activity.Treinando));
			treinaDeAntes = f.train;
		}
		finally
		{
			GainKnobs.PesoDemaisTreinaDeTeste = false;
			DefinirAtividade(pl, Protocol.Activity.Parado);
		}
		AfirmarGm("P10. (defeito injetado: o peso demais que rende, o jogo de antes) a 20x a frase de vestir promete 8x de ganho, o T rende como a 4x, o "
				  + "painel diz 8x e o pedido de treinar passa -- as reguas P0, P1, P5 e P6 REPROVAM",
				  vestiuDeAntes.Any(s => s.Contains("e 8x de ganho no treino")) && tDeAntes.Bp > 0 && painelDeAntes > 1 && treinaDeAntes
				  && !pedidoDeAntes.Any(s => s.Contains("com esse peso")),
				  $"vestir: \"{string.Join(" | ", vestiuDeAntes)}\"; T +{tDeAntes.Bp:0.###}; painel {painelDeAntes:0.##}x; treina {treinaDeAntes}");

		Vestir("0");
		pl.Mochila.Tirar(pesos);
	}

	// =====================================================================
	// G) GRAVIDADE DEMAIS NAO TREINA (o pedido 117 do dono, 2026-10-27)
	// =====================================================================
	/// <summary>
	/// *"faça com q a gravidade assim como o peso, se ela for mt acima da sua maestria (4x) vc n consegue nem treinar nela"*. Sem peso nenhum,
	/// a gravidade do chao contra a maestria 1, pelas mesmas portas da familia P:
	///   G0  a 4x (no limite) o T, a meditacao, a luta e o ki rendem, e o pedido de treinar passa;
	///   G1-G4  a 5x nada rende -- nem o T, nem a meditacao, nem a luta, nem o ki;
	///   G5  o painel diz 0x (o `MultiplicadorDeGanho` e a ficha lenta);
	///   G6  o pedido de treinar e o de meditar sao recusados com o aviso da gravidade;
	///   G7  o treino em curso a 4x cai quando a gravidade sobe a 5x, sem render nada;
	///   G8  a maestria do chao continua subindo a 5x (o `GravGain`): e ela que tira o corpo dali.
	/// </summary>
	private void AGravidadeDemaisNaoTreinaGm(ServerPlayer pl)
	{
		GD.Print("[gravmeta] -- G) gravidade acima de 4x a maestria: o treino nao rende, o pedido e recusado, o painel diz 0x, a maestria do chao sobe --");
		PalcoGm(pl);
		Fighter f = pl.Ficha;

		void Gravidade(double g)
		{
			f.Planetgrav = g;
			f.gravmult = 0;
			f.GravMastered = 1;
			f.stamina = f.maxstamina;
			f.Ki = f.MaxKi;
			f.Statify();
			f.PowerLevel(agoraMs: NowMs());
			f.WeightTick();
		}

		// O QUE CADA ATIVIDADE DO CORE RENDE (BP, Ki base e folego maximo) -- o molde da familia P
		(double Bp, double Ki, double Folego) Rende(Action atividade)
		{
			f.BPBuffer = 0;
			f.Gaintimer = 0;
			f.tmp_activ_gains = 0;
			f.aquecimento = f.aquecidoAte = 0;   // (2026-12-10, o pedido 364) a barra e o prazo do aquecido: nenhuma medida herda os de outra
			f.minuteshot = false;
			double bp0 = f.BP, ki0 = f.baseKi, st0 = f.maxstamina;
			for (int i = 0; i < 20; i++) atividade();
			return (f.BP - bp0, f.baseKi - ki0, f.maxstamina - st0);
		}
		var treino = new Random(11);
		(double Bp, double Ki, double Folego) T() => Rende(() => f.TrainGain(treino, 3));
		(double Bp, double Ki, double Folego) Med() => Rende(() => f.MedGain(treino));
		(double Bp, double Ki, double Folego) Luta() => Rende(() => f.AttackGain(treino));
		(double Bp, double Ki, double Folego) Ki() => Rende(() => f.BlastGain(treino, 1, ignoreMinuteshot: true));

		// ---- G0) a 4x, no limite: tudo rende, e o pedido passa
		Gravidade(4);
		var t4 = T();
		var med4 = Med();
		var luta4 = Luta();
		var ki4 = Ki();
		Gravidade(4);
		DefinirAtividade(pl, Protocol.Activity.Treinando);
		bool aceito4 = f.train;
		DefinirAtividade(pl, Protocol.Activity.Parado);
		AfirmarGm("G0. a 4x a maestria (no limite) o T, a meditacao, a luta e o ki rendem, e o pedido de treinar passa",
				  t4.Bp > 0 && med4.Bp > 0 && luta4.Bp > 0 && ki4.Bp > 0 && aceito4,
				  $"T +{t4.Bp:0.###}, med +{med4.Bp:0.###}, luta +{luta4.Bp:0.###}, ki +{ki4.Bp:0.###}; aceito {aceito4}");

		// ---- G1-G4) a 5x, nada rende
		Gravidade(5);
		var t5 = T();
		var med5 = Med();
		var luta5 = Luta();
		var ki5 = Ki();
		AfirmarGm("G1. **A 5x A MAESTRIA O T NAO RENDE NADA** (*\"vc n consegue nem treinar nela\"*): nem BP, nem Ki, nem folego",
				  t5.Bp == 0 && t5.Ki == 0 && t5.Folego == 0, $"BP +{t5.Bp}, Ki +{t5.Ki}, folego +{t5.Folego}");
		AfirmarGm("G2. ...nem a MEDITACAO", med5.Bp == 0 && med5.Ki == 0, $"BP +{med5.Bp}, Ki +{med5.Ki}");
		AfirmarGm("G3. ...nem a LUTA", luta5.Bp == 0 && luta5.Folego == 0, $"BP +{luta5.Bp}, folego +{luta5.Folego}");
		AfirmarGm("G4. ...nem o KI", ki5.Bp == 0 && ki5.Ki == 0, $"BP +{ki5.Bp}, Ki +{ki5.Ki}");

		// ---- G5) o painel
		Gravidade(5);
		double painel5 = f.MultiplicadorDeGanho();
		var fio = FichaLentaGm(pl);
		AfirmarGm("G5. **O PAINEL DIZ 0x**: o ganho do treino da ficha lenta e zero a 5x a maestria",
				  painel5 == 0 && fio is { } lento && lento.GanhoDeTreino == 0, $"painel {painel5}; no fio {fio?.GanhoDeTreino}");

		// ---- G6) o pedido de producao, recusado com o aviso
		Gravidade(5);
		List<string> pedidoT = Ouvir(() => DefinirAtividade(pl, Protocol.Activity.Treinando));
		bool treina = f.train;
		List<string> pedidoMed = Ouvir(() => DefinirAtividade(pl, Protocol.Activity.Meditando));
		bool medita = f.med;
		DefinirAtividade(pl, Protocol.Activity.Parado);
		AfirmarGm("G6. **O PEDIDO DE TREINAR E RECUSADO, COM O AVISO DA GRAVIDADE** -- e o de meditar tambem",
				  !treina && !medita
				  && pedidoT.Any(s => s.Contains("nessa gravidade você não consegue treinar") && s.Contains("4x"))
				  && pedidoMed.Any(s => s.Contains("nessa gravidade você não consegue meditar")),
				  $"treina {treina}, medita {medita}; disse \"{string.Join(" | ", pedidoT.Concat(pedidoMed))}\"");

		// ---- G7) o treino em curso: comeca a 4x (aceito, e rende pelo `Treinar` de producao), a gravidade sobe a 5x, e o passe seguinte o derruba
		Gravidade(4);
		DefinirAtividade(pl, Protocol.Activity.Treinando);
		bool comecou = f.train;
		double bpAntes = f.BP;
		for (int i = 0; i < 10; i++) { f.stamina = f.maxstamina; Treinar(pl); }
		double rendeuEmCurso = f.BP - bpAntes;
		Gravidade(5);
		bpAntes = f.BP;
		List<string> caiu = Ouvir(() => Treinar(pl));
		double rendeuNoPasseQueCaiu = f.BP - bpAntes;
		DefinirAtividade(pl, Protocol.Activity.Parado);
		AfirmarGm("G7. **O TREINO EM CURSO CAI QUANDO A GRAVIDADE PASSA DE 4x A MAESTRIA**: a 4x o `Treinar` de producao rende; a 5x o passe seguinte "
				  + "derruba o treino com o aviso, sem render nada",
				  comecou && rendeuEmCurso > 0 && !f.train && rendeuNoPasseQueCaiu == 0
				  && caiu.Any(s => s.Contains("a gravidade daqui passou de 4x a sua maestria") && s.Contains("você para de treinar")),
				  $"comecou {comecou}, rendeu +{rendeuEmCurso:0.###}; depois treina {f.train}, +{rendeuNoPasseQueCaiu}; disse \"{string.Join(" | ", caiu)}\"");

		// ---- G8) a maestria do chao continua subindo -- e ela que tira o corpo dali
		Gravidade(5);
		double maestriaAntes = f.GravMastered;
		for (int i = 0; i < 5; i++) f.GravGain();
		AfirmarGm("G8. a 5x a MAESTRIA DO CHAO continua subindo a cada passe (o `GravGain`): o corpo se acostuma e volta a treinar",
				  f.GravMastered > maestriaAntes, $"maestria {maestriaAntes:0.#####} -> {f.GravMastered:0.#####}");

		Gravidade(1);
	}

	// =====================================================================
	// M) O MORTO SENTE O CHAO
	// =====================================================================
	private void OMortoSenteOChaoGm(ServerPlayer pl)
	{
		GD.Print("[gravmeta] -- M) o MORTO DE PE sente o peso e a gravidade como o vivo, em todo lugar; a morte dele e a mesa do Enma --");
		PalcoGm(pl, 50_000);
		Fighter f = pl.Ficha;
		const float T = ZoneCollision.TileSize;
		ZoneKey inferno = ZoneKey.Premade(Alem.ZonaDoInferno);
		ZoneKey alem = ZoneKey.Premade(Alem.ZonaDoOutroMundo);
		ZoneKey vegeta = ZoneKey.Premade("Vegeta");
		Vec2 portao = PortaoDoInferno(inferno);
		Vec2 mesa = MesaDoEnma(alem);
		Vec2 doKaioh = MapaDaZonaOuCatalogo(alem)?.PontoLivrePerto(new Vec2(150 * T + T / 2, 20 * T + T / 2)) ?? new Vec2(150 * T, 20 * T);
		Vec2 emVegeta = PontoDeNascimento(vegeta);
		string pesos = PesoDeTreino.IdDe(f.weight_cap_hw * 20, "");
		pl.Mochila.Guardar(pesos);

		// O CORPO NUM ESTADO DE MORTE, NUM LUGAR: inteiro e de pe, sem briga e sem peso, com a maestria de quem nunca treinou gravidade (1x)
		void Por(ZoneKey zona, Vec2 onde, bool viajou, bool manteveOCorpo = false, bool comPasse = false)
		{
			AjustarPeso(pl, pesos, "0");
			pl.Combate.Curar();
			f.dead = true;
			f.KO = false;
			pl.MorteJaViajou = viajou;
			pl.RelogioDaMorte = long.MaxValue;
			f.KeepsBody = manteveOCorpo;
			f.passe_do_enma_ate = comPasse ? NowMs() + 3_600_000 : 0;
			pl.PassagemAte = 0;
			f.hell_lockout_until = 0;
			pl.Combate.LutandoDeVerdade = pl.Combate.EmCombate = pl.Combate.BrigandoComAlguem = 0;
			MoveToZone(pl.Id, zona, onde);
			f.GravMastered = 1;
			f.Statify();
			f.PowerLevel(agoraMs: NowMs());
			f.WeightTick();
			_avisoDeEsmagamento.Remove(pl.Id);
		}
		void EmFarrapos()
		{
			foreach (Jandirus.Core.Combat.BodyPart p in pl.Combate.Corpo.Partes) p.Vida = p.VidaMax * 0.04;
			pl.Combate.SincronizarVida();
		}
		// UM SEGUNDO DE PRODUCAO (o `TickDoEsmagamento` do bloco de 1 Hz), com o que se pergunta antes e o que se ouviu -- e (2026-12-07, o
		// pedido 311) o que o NUCLEO perdeu (a barra VIDA do HUD, o pedido 127): o fantasma que domina 1x num chao de 10x e o novato
		// aliviado, que perde 0,225 por segundo -- o `HP` da ficha e a media do corpo inteiro e cai menos que meio ponto
		double NucleoM() => Jandirus.Core.Combat.Body.VidaQueDerruba(pl.Combate.Corpo.Partes.Select(p => (p.Nome, p.Vida, p.Decepado))) ?? -1;
		(bool Preso, bool Anda, double HpAntes, double Hp, List<string> Disse, string Zona, bool Ko, double Perdeu) UmSegundo()
		{
			bool preso = PrensadoPelaGravidade(pl), anda = PodeMexerOCorpo(pl);
			double hpAntes = f.HP, nucleoAntes = NucleoM();
			_avisoDeEsmagamento.Remove(pl.Id);
			List<string> disse = Ouvir(TickDoEsmagamento);
			return (preso, anda, hpAntes, f.HP, disse, pl.Zone.Name, f.KO, nucleoAntes - NucleoM());
		}
		static bool Disse(List<string> falas, string trecho) => falas.Any(s => s.Contains(trecho, StringComparison.OrdinalIgnoreCase));
		static string Falas(List<string> falas) => string.Join(" | ", falas);

		// M1. O FANTASMA NO INFERNO (10x), dominando 1x
		Por(inferno, portao, viajou: true);
		AfirmarGm("(montagem) o fantasma de pe no Inferno: morto, `MortoDePe`, o chao puxa 10x e ele domina 1x (a razao 10)",
				  f.dead && pl.MortoDePe && pl.Zone.Equals(inferno) && Esmagamento.Gravidade(f) == 10 && Math.Abs(Esmagamento.Razao(f) - 10) < 1e-9,
				  $"morto {f.dead}; de pe {pl.MortoDePe}; zona {pl.Zone.Name}; gravidade {Esmagamento.Gravidade(f)}; razao {Esmagamento.Razao(f):0.##}");
		var noInferno = UmSegundo();
		AfirmarGm("M1. **O MORTO SOFRE A GRAVIDADE** (*\"faça com q morto sofra dano de peso e gravidade\"*): no Inferno o fantasma fica PRESO no chao, "
				  + "perde vida no segundo de esmagamento e le o aviso -- como o vivo (o pedido 311: o nucleo perde 0,225, o alivio do novato que domina 1x)",
				  noInferno.Preso && !noInferno.Anda && Math.Abs(noInferno.Perdeu - 0.225) < 1e-9 && Disse(noInferno.Disse, "ESMAGANDO SEU CORPO"),
				  $"preso {noInferno.Preso}; anda {noInferno.Anda}; nucleo -{noInferno.Perdeu:0.######}; disse \"{Falas(noInferno.Disse)}\"");

		// M2. O CORPO EM FARRAPOS SE DESFAZ -- e a morte do morto e a de sempre: a mesa do Enma
		Por(inferno, portao, viajou: true);
		EmFarrapos();
		var desfeito = UmSegundo();
		AfirmarGm("M2. **O CORPO EM FARRAPOS SE DESFAZ, E O MORTO ACORDA NA MESA DO ENMA**: a 4% de vida e na razao 10, um segundo de esmagamento o desfaz "
				  + "(o corpo em farrapos do DM: a razao 4 ou mais e a vida em 5 ou menos -- desde o pedido 311 o dano do novato e pequeno; com a frase "
				  + "do `Body_Parts` do DM) -- e ele \"morre de novo\" como o morto morre: curado, na mesa do Enma, em coma curto",
				  desfeito.Zona == Alem.ZonaDoOutroMundo && Vec2.Distance(pl.Pos, mesa) < 4 * T && f.dead && desfeito.Ko && f.HP > 99
				  && Disse(desfeito.Disse, "vence o que restava do seu corpo") && Disse(desfeito.Disse, "acorda de novo na mesa do Enma")
				  // (2026-10-28, o pedido 143) e o segundo que o desfez para ali: na mesa (1x) ninguem le que a gravidade o esmaga -- (2026-12-07,
				  // o pedido 311) nem que desmaiou esmagado: o novato aliviado cai e se desfaz no mesmo segundo
				  && !Disse(desfeito.Disse, "ESMAGANDO") && !Disse(desfeito.Disse, "desmaiou esmagado"),
				  $"zona {desfeito.Zona}; a {Vec2.Distance(pl.Pos, mesa) / T:0.#} tiles da mesa; morto {f.dead}; coma {desfeito.Ko}; vida {f.HP:0.#}; "
				  + $"disse \"{Falas(desfeito.Disse)}\"");

		// M3. NUMA ILHA DO OUTRO MUNDO (o planeta do Sr. Kaioh, 10x)
		Por(alem, doKaioh, viajou: true);
		var naIlha = UmSegundo();
		AfirmarGm("M3. **...E NAS ILHAS DO OUTRO MUNDO** (\"Tudo, inclusive o 10x do Alem\"): no planeta do Sr. Kaioh o fantasma que domina 1x fica preso e se machuca "
				  + "(o pedido 311: o nucleo perde 0,225, o alivio do novato)",
				  pl.IlhaDoOutroMundo != null && Esmagamento.Gravidade(f) == 10 && naIlha.Preso && Math.Abs(naIlha.Perdeu - 0.225) < 1e-9,
				  $"ilha '{pl.IlhaDoOutroMundo}'; gravidade {Esmagamento.Gravidade(f)}; preso {naIlha.Preso}; nucleo -{naIlha.Perdeu:0.######}");

		// M4. O MORTO DO PASSE DO ENMA, ENTRE OS VIVOS (Vegeta, 10x)
		Por(vegeta, emVegeta, viajou: true, comPasse: true);
		var comPasse = UmSegundo();
		AfirmarGm("M4. **...E EM TODO LUGAR**: o morto com o passe do Enma em Vegeta (de pe entre os vivos) fica preso e se machuca como o vivo de la "
				  + "(o pedido 311: o nucleo perde 0,225, o alivio do novato)",
				  pl.MortoDePe && pl.EmVisita && Esmagamento.Gravidade(f) == 10 && comPasse.Preso && Math.Abs(comPasse.Perdeu - 0.225) < 1e-9,
				  $"de pe {pl.MortoDePe}; passe {pl.EmVisita}; gravidade {Esmagamento.Gravidade(f)}; preso {comPasse.Preso}; nucleo -{comPasse.Perdeu:0.######}");

		// M5. O PESO: o fantasma na mesa do Enma (1x), com o peso a 5x o limite do corpo. SO o verbo de producao (ele roda o tique inteiro): um
		// `WeightTick` solto depois dele, sem o `PowerLevel` no meio, inflava o recorde do corpo com o poder ainda sem o peso (a armadilha que o
		// `AjustarPeso` documenta) -- a r1 mediu a razao 2,6 em vez de 5.
		Por(alem, mesa, viajou: true);
		AjustarPeso(pl, pesos, "25");
		var comPeso = UmSegundo();
		AfirmarGm("M5. **...E O PESO TAMBEM**: na mesa do Enma (1x), com o peso a 5x o limite do corpo, o fantasma fica preso, se machuca e le que e o PESO",
				  Math.Abs(f.weight_ratio - 5) < 0.05 && Esmagamento.PorPeso(f) && comPeso.Preso && comPeso.Hp < comPeso.HpAntes - 0.5
				  && Disse(comPeso.Disse, "PESO ESTÁ ESMAGANDO"),
				  $"razao do peso {f.weight_ratio:0.##}; preso {comPeso.Preso}; vida {comPeso.HpAntes:0.#} -> {comPeso.Hp:0.#}; disse \"{Falas(comPeso.Disse)}\"");

		// M6. O CADAVER DOS 2 s (morto, antes da viagem) em Vegeta: fica de fora
		Por(vegeta, emVegeta, viajou: false);
		EmFarrapos();
		var cadaver = UmSegundo();
		AfirmarGm("M6. **O CADAVER DOS 2 s FICA DE FORA**: o corpo no chao antes da viagem, em Vegeta, nao e prensado nem ferido, nao se desfaz e nao ouve aviso",
				  EhCadaver(pl) && !cadaver.Preso && !EsmagadoAgora(pl) && Math.Abs(cadaver.Hp - cadaver.HpAntes) < 1e-9 && cadaver.Zona == "Vegeta"
				  && !Disse(cadaver.Disse, "ESMAGANDO") && !Disse(cadaver.Disse, "vence o que restava"),
				  $"cadaver {EhCadaver(pl)}; preso {cadaver.Preso}; vida {cadaver.HpAntes:0.#} -> {cadaver.Hp:0.#}; zona {cadaver.Zona}; disse \"{Falas(cadaver.Disse)}\"");

		// M7. QUEM FICOU COM O CORPO (`KeepsBody`) em Vegeta: como no DM -- esmagado (o aviso), mas cadaver: sem dano e sem se desfazer -- e
		// (2026-12-07, o pedido 311) com a maquina em 1 (11x): a 10x o corpo de jogador que domina 1x e o novato aliviado, que ninguem derruba
		// na hora, e a regua do nocaute do cadaver deixaria de pegar a guarda do tique (`OCorpoSeDesfazNoChao`)
		Por(vegeta, emVegeta, viajou: true, manteveOCorpo: true);
		f.gravmult = 1;
		EmFarrapos();
		var comCorpo = UmSegundo();
		AfirmarGm("M7. quem ficou com o corpo (`KeepsBody`) continua como no DM: e esmagado (le o aviso), mas e cadaver -- nao se fere e nao se desfaz",
				  EsmagadoAgora(pl) && Math.Abs(comCorpo.Hp - comCorpo.HpAntes) < 1e-9 && comCorpo.Zona == "Vegeta" && f.dead
				  && !comCorpo.Ko   // (2026-10-28, o pedido 143) nem o nocaute na hora (a 11x desde 2026-12-07, o pedido 311): cair nao e com o cadaver
				  && Disse(comCorpo.Disse, "ESMAGANDO") && !Disse(comCorpo.Disse, "vence o que restava"),
				  $"esmagado {EsmagadoAgora(pl)}; vida {comCorpo.HpAntes:0.#} -> {comCorpo.Hp:0.#}; zona {comCorpo.Zona}; disse \"{Falas(comCorpo.Disse)}\"");
		f.KeepsBody = false;
		f.gravmult = 0;

		// M8. A SAIDA: a maestria sobe estando no Inferno (o `GravGain` de cada passe de ficha, treinando ou nao) -- o laco preso -> morte ->
		// mesa -> volta (a pena puxa de volta ao portao) acaba quando ela alcanca a gravidade, ou quando a pena acaba (1 h no maximo)
		Por(inferno, portao, viajou: true);
		double maestria0 = f.GravMastered;
		for (int i = 0; i < 300; i++) Treinar(pl);
		double porMinuto = f.GravMastered - maestria0;
		double minAte4 = porMinuto > 0 ? (10.0 / Esmagamento.RazaoQuePrende - maestria0) / porMinuto : double.PositiveInfinity;
		double minAte1 = porMinuto > 0 ? (10.0 - maestria0) / porMinuto : double.PositiveInfinity;
		AfirmarGm("M8. **A SAIDA**: no Inferno a maestria do fantasma sobe a cada passe de ficha (um minuto de `Treinar` de producao, parado) -- o corpo "
				  + "preso se acostuma e deixa de ser preso (e ferido), entao o laco preso -> mesa do Enma -> portao nao trava ninguem pra sempre",
				  // (2026-12-07, o pedido 311) o "3x mais devagar" de baixo e de 10x pra cima: o fantasma que domina 1x sobe 10x mais depressa, e
				  // o limiar fica o piso do lento
				  porMinuto > 0.2 / 3,   // (2026-10-28, o pedido 143) a maestria sobe 3x mais devagar: o limiar de antes (0,2) dividido por 3
				  $"+{porMinuto:0.###}x por minuto: solta (razao abaixo de 4) em ~{minAte4:0.#} min e sem dano (razao 1) em ~{minAte1:0.#} min");

		// M9. O CONTRA-EXEMPLO: o morto de pe volta a nao sentir o chao (o `!dead || KeepsBody` do DM)
		MortoSemPesoDeTeste = true;
		try
		{
			Por(inferno, portao, viajou: true);
			var deAntes = UmSegundo();
			Por(inferno, portao, viajou: true);
			EmFarrapos();
			var farraposDeAntes = UmSegundo();
			AfirmarGm("M9. (defeito injetado: o morto isento do DM, o jogo de antes) no Inferno o fantasma anda solto, nao se fere nem le aviso, e em farrapos "
					  + "nao se desfaz -- as reguas M1 e M2 REPROVAM",
					  !deAntes.Preso && deAntes.Anda && Math.Abs(deAntes.Hp - deAntes.HpAntes) < 1e-9 && !Disse(deAntes.Disse, "ESMAGANDO")
					  && farraposDeAntes.Zona == Alem.ZonaDoInferno && !Disse(farraposDeAntes.Disse, "vence o que restava"),
					  $"preso {deAntes.Preso}; anda {deAntes.Anda}; vida {deAntes.HpAntes:0.#} -> {deAntes.Hp:0.#}; em farrapos ficou em {farraposDeAntes.Zona}");
		}
		finally { MortoSemPesoDeTeste = false; }

		AjustarPeso(pl, pesos, "0");
		pl.Mochila.Tirar(pesos);
	}

	// =====================================================================
	// X) OS DEGRAUS DA GRAVIDADE (o pedido 143)
	// =====================================================================
	/// <summary>
	/// *"caso o personagem esteja em uma gravidade 3 vezes acima do cap dele, tome um dano MUITO alto ao ponto de quase morrer na hora uns 5
	/// segundos ate desmaiar, passou de 5x é insta KO e se ficar la mais tempo morre. permita gravidade matar majin tb"* -- e, perguntado,
	/// "uma hora morre", "5s", "Todas essas tambem" e "Uma vez so". Pela porta de producao (o `TickDoEsmagamento` de 1 Hz), o vivo na Terra
	/// dominando 10x e o chao puxando a gravidade escolhida -- os numeros das reguas sao os do pedido, nao os do Core:
	///   X1  a 3x (30 contra 10) o corpo fica de pe quatro segundos e cai no quinto, quase morto (abaixo de 20% de vida);
	///   X2  ...e, caido la, morre (em ate 3 segundos), lendo que foi a gravidade;
	///   X3  logo abaixo de 3x (29) cinco segundos nao derrubam ninguem -- o degrau e a 3x;
	///   X4  acima de 5x (60 contra 10) o nocaute e no primeiro segundo, e o corpo caido morre no quinto (vivo no quarto);
	///   X5  a 5x exata (50) o primeiro segundo nao nocauteia -- e o "passou de 5x";
	///   X6  a gravidade MATA o Majin (que se desfazia) e o Yardrat (que entrava em coma);
	///   X7  contra-exemplo: `GravidadePoupaQuemRegeneraDeTeste` -- o Majin se desfaz, o Yardrat fica em coma e ninguem morre;
	///   X8  a maestria sobe 3x mais devagar: o passe do `GravGain` e o soco do `AttackGain` de quem domina 10x rendem a conta do DM dividida
	///       por 3 (2026-12-07, o pedido 311: de 10x pra cima; abaixo ela sobe 10x mais depressa, a familia Z);
	///   X9  o login poda a maestria acima de 50x pra 50x UMA vez (o save de antes), e quem nasce agora ja vem podado.
	/// </summary>
	private void OsDegrausDaGravidadeGm(ServerPlayer pl)
	{
		GD.Print("[gravmeta] -- X) os degraus da gravidade (o pedido 143): a 3x o desmaio no quinto segundo, acima de 5x o nocaute na hora e a morte no "
				 + "quinto, a gravidade mata quem regenera, a maestria 3x mais lenta (de 10x pra cima, desde o pedido 311) e a poda de 50x no login --");
		Fighter f = pl.Ficha;
		string racaGuardada = pl.Race, racaDaFichaGuardada = f.Race;
		var regenGuardado = pl.Combate.Corpo.Regen;

		// O VIVO DE PE NA TERRA, inteiro e sem briga, dominando 10x, com o chao puxando `gravidade` -- a razao e gravidade/10. A raca dada
		// troca o corpo inteiro (o nome e o eixo da cura, como o `PrepararCombate` monta); sem raca, o corpo da bancada.
		void Por(double gravidade, string raca = "")
		{
			PalcoGm(pl, 50_000);
			pl.Race = raca.Length > 0 ? raca : racaGuardada;
			f.Race = raca.Length > 0 ? raca : racaDaFichaGuardada;
			pl.Combate.Corpo.Regen = raca.Length > 0 ? EixoDeRegen(raca, f) : regenGuardado;
			pl.Combate.Curar();
			f.Planetgrav = gravidade;
			f.gravmult = 0;
			f.GravMastered = 10;
			f.stamina = f.maxstamina;
			f.Statify();
			f.PowerLevel(agoraMs: NowMs());
			f.WeightTick();
			_avisoDeEsmagamento.Remove(pl.Id);
		}
		// N SEGUNDOS DE PRODUCAO: o estado do corpo depois de cada um, e tudo o que ele ouviu. A VIDA QUE CONTA e a do NUCLEO (a pior entre
		// a cabeca, o torso e o abdomen -- a barra VIDA do HUD, o pedido 127): o `HP` da ficha e a media do corpo inteiro, e os aninhados so
		// levam o repique, entao ele cai mais devagar que o nucleo que derruba (a r2 mediu 46 no quinto segundo, com o nucleo a 15).
		(List<(bool Ko, bool Morto, double Hp, double Nucleo)> Passos, List<string> Disse) Segundos(int n)
		{
			var passos = new List<(bool Ko, bool Morto, double Hp, double Nucleo)>();
			var disse = new List<string>();
			for (int i = 0; i < n; i++)
			{
				disse.AddRange(Ouvir(TickDoEsmagamento));
				double nucleo = Jandirus.Core.Combat.Body.VidaQueDerruba(
					pl.Combate.Corpo.Partes.Select(p => (p.Nome, p.Vida, p.Decepado))) ?? -1;
				passos.Add((f.KO, f.dead, f.HP, nucleo));
			}
			return (passos, disse);
		}
		static string Linha(List<(bool Ko, bool Morto, double Hp, double Nucleo)> passos) =>
			string.Join(" ", passos.Select((p, i) => $"{i + 1}s:{(p.Morto ? "MORTO" : p.Ko ? "KO" : "pe")}/{p.Hp:0}|{p.Nucleo:0}"));
		static bool Disse(List<string> falas, string trecho) => falas.Any(s => s.Contains(trecho, StringComparison.OrdinalIgnoreCase));

		try
		{
			// ---- X1/X2) a 3x a maestria: de pe ate o quarto segundo, no chao no quinto, quase morto -- e caido la, morre
			Por(30);
			AfirmarGm("(montagem) o vivo de pe na Terra, dominando 10x, num chao de 30x (a razao 3) e sem nada que o blinde",
					  !f.dead && !f.KO && f.GravMastered == 10 && f.Planetgrav + f.gravmult == 30 && pl.Combate is { Blindado: false } && EsmagadoAgora(pl),
					  $"morto {f.dead}; KO {f.KO}; maestria {f.GravMastered}; chao {f.Planetgrav + f.gravmult}; esmagado {EsmagadoAgora(pl)}");
			var tres = Segundos(8);
			bool dePeAteOQuarto = tres.Passos.Take(4).All(p => !p.Ko && !p.Morto);
			var q5 = tres.Passos[4];
			bool caiNoQuinto = q5.Ko && !q5.Morto && q5.Nucleo < 20 && q5.Nucleo > 0;
			AfirmarGm("X1. **A 3x A MAESTRIA, O DANO MUITO ALTO: DE PE QUATRO SEGUNDOS E NO CHAO NO QUINTO, QUASE MORTO** (*\"tome um dano MUITO alto ao ponto "
					  + "de quase morrer na hora uns 5 segundos ate desmaiar\"*): 30x de chao contra 10x dominada -- a barra VIDA (o nucleo) abaixo de 20%",
					  dePeAteOQuarto && caiNoQuinto, "vida|nucleo " + Linha(tres.Passos));
			int caiu = tres.Passos.FindIndex(p => p.Ko), morreu = tres.Passos.FindIndex(p => p.Morto);
			AfirmarGm("X2. **...E CAIDO LA, MORRE** (*\"se cair em qualquer multiplicador e continuar levando dano sem sair da gravidade a tempo, uma hora "
					  + "morre\"*): em ate 3 segundos depois de cair, lendo que foi a gravidade",
					  caiu >= 0 && morreu > caiu && morreu - caiu <= 3 && f.dead && Disse(tres.Disse, "a gravidade vence o que restava do seu corpo"),
					  $"{Linha(tres.Passos)}; disse \"{string.Join(" | ", tres.Disse.TakeLast(3))}\"");

			// ---- X3) logo abaixo de 3x: cinco segundos nao derrubam
			Por(29);
			var quase = Segundos(5);
			AfirmarGm("X3. **O DEGRAU E A 3x**: logo abaixo (29x contra 10x) cinco segundos de esmagamento nao derrubam ninguem -- o dano e o de sempre, pequeno",
					  quase.Passos.All(p => !p.Ko && !p.Morto) && quase.Passos[^1].Hp > 80, Linha(quase.Passos));

			// ---- X4) acima de 5x: o nocaute no primeiro segundo, vivo no quarto, morto no quinto
			Por(60);
			var seis = Segundos(6);
			AfirmarGm("X4. **ACIMA DE 5x O NOCAUTE E NA HORA E O CORPO CAIDO MORRE NO QUINTO SEGUNDO** (*\"passou de 5x é insta KO e se ficar la mais tempo "
					  + "morre\"*, \"5s\"): 60x de chao contra 10x dominada -- no chao no primeiro segundo, vivo no quarto, morto no quinto",
					  seis.Passos[0].Ko && !seis.Passos[0].Morto && !seis.Passos[3].Morto && seis.Passos[4].Morto && Disse(seis.Disse, "a gravidade vence o que restava"),
					  Linha(seis.Passos));

			// ---- X5) a 5x exata: o primeiro segundo nao nocauteia
			Por(50);
			var cinco = Segundos(1);
			AfirmarGm("X5. **E \"PASSOU DE 5x\"**: a 5x exata (50x contra 10x) o primeiro segundo machuca e nao nocauteia",
					  !cinco.Passos[0].Ko && !cinco.Passos[0].Morto && cinco.Passos[0].Hp < 100, Linha(cinco.Passos));

			// ---- X6) a gravidade mata quem regenera: o Majin e o Yardrat
			Por(60, "Majin");
			bool ehMajin = CorpoDeMajin(pl);
			var majin = Segundos(6);
			bool majinMorreu = f.dead, majinDesfeito = pl.Combate.Desfeito;
			Por(60, "Yardrat");
			bool yardratRegenera = pl.Combate.Corpo.RegeneraDecepado;
			var yardrat = Segundos(6);
			bool yardratMorreu = f.dead;
			AfirmarGm("X6. **A GRAVIDADE MATA O MAJIN E QUEM ENTRAVA EM COMA** (*\"permita gravidade matar majin tb\"*, \"Todas essas tambem\"): acima de 5x o "
					  + "Majin morre em vez de se desfazer, e o Yardrat (que refaz membro) morre em vez de cair em coma",
					  ehMajin && majinMorreu && !majinDesfeito && yardratRegenera && yardratMorreu,
					  $"Majin (corpo de Majin {ehMajin}): {Linha(majin.Passos)}, desfeito {majinDesfeito}; Yardrat (regenera {yardratRegenera}): {Linha(yardrat.Passos)}");

			// ---- X7) o contra-exemplo: a gravidade volta a poupar quem regenera
			GravidadePoupaQuemRegeneraDeTeste = true;
			try
			{
				Por(60, "Majin");
				var majinPoupado = Segundos(6);
				bool desfez = pl.Combate.Desfeito, morreuPoupado = f.dead;
				Por(60, "Yardrat");
				var yardratPoupado = Segundos(6);
				AfirmarGm("X7. (defeito injetado: a gravidade que poupa quem regenera, o jogo de antes) o Majin se desfaz, o Yardrat fica em coma e ninguem "
						  + "morre -- a regua X6 REPROVA",
						  desfez && !morreuPoupado && !f.dead && f.KO,
						  $"Majin: {Linha(majinPoupado.Passos)}, desfeito {desfez}; Yardrat: {Linha(yardratPoupado.Passos)}");
			}
			finally { GravidadePoupaQuemRegeneraDeTeste = false; }

			// ---- X8) a maestria 3x mais lenta: o passe de ficha e o soco, contra a conta do DM / 3 -- (2026-12-07, o pedido 311) dominando 10x
			// (abaixo disso ela sobe 10x mais depressa, a familia Z): o passe num chao de 30x e o soco num de 40x (4x a maestria, o limite do treino)
			PalcoGm(pl);
			pl.Race = racaGuardada;
			f.Race = racaDaFichaGuardada;
			pl.Combate.Corpo.Regen = regenGuardado;
			f.Planetgrav = 30;
			f.GravMastered = 10;
			f.GravGain();
			double passe = f.GravMastered - 10;
			double passeDoDm = 0.001 + GainKnobs.BPTickDoDm * 10 * 30 * f.GravMod * GainKnobs.GlobalGravGain * 0.02;
			f.Planetgrav = 40;
			f.GravMastered = 10;
			f.AttackGain(new Random(5));
			double soco = f.GravMastered - 10;
			double socoDoDm = 0.00001 * 40 * f.GravMod * GainKnobs.GlobalGravGain;
			AfirmarGm("X8. **A MAESTRIA SOBE 3x MAIS DEVAGAR** (*\"triplique o tempo da maestria\"*): de 10x pra cima (o pedido 311), dominando 10x, o passe "
					  + "de ficha num chao de 30x e o soco num de 40x rendem a conta do DM dividida por 3",
					  passe > 0 && soco > 0 && Math.Abs(passe * 3 / passeDoDm - 1) < 1e-9 && Math.Abs(soco * 3 / socoDoDm - 1) < 1e-9,
					  $"passe +{passe:0.########} (DM {passeDoDm:0.########}, razao {passeDoDm / Math.Max(passe, 1e-300):0.###}); soco +{soco:0.##########} "
					  + $"(DM {socoDoDm:0.##########}, razao {socoDoDm / Math.Max(soco, 1e-300):0.###})");

			// ---- X9) a poda no login, pelo caminho do disco (o `DeJogador` serializado e lido de volta num corpo novo, como o login faz)
			PalcoGm(pl);
			var opcoes = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
			(double Maestria, bool Podada) Relogar(double maestria, bool jaPodada)
			{
				CharacterSave lido = System.Text.Json.JsonSerializer.Deserialize<CharacterSave>(
					System.Text.Json.JsonSerializer.Serialize(AccountStore.DeJogador(pl, NowMs()), opcoes), opcoes)!;
				lido.Ficha.GravMastered = maestria;
				lido.Ficha.MaestriaPodada = jaPodada;
				var novo = new ServerPlayer();
				AccountStore.ParaJogador(lido, novo);
				return (novo.Ficha.GravMastered, novo.Ficha.MaestriaPodada);
			}
			var de80 = Relogar(80, jaPodada: false);
			var jaPodado = Relogar(80, jaPodada: true);
			var de30 = Relogar(30, jaPodada: false);
			Fighter novato = Nascer(new Jandirus.Core.Races.CharacterDraft { Name = "Novato", Race = "Human", Planet = "Earth", Gender = "Male", Age = 18 }, "Novato");
			AfirmarGm("X9. **QUEM TINHA MAIS DE 50x VOLTA PRA 50x, UMA VEZ** (*\"faça com quem tem mais de 50x gravidade masterizada, volte pra 50x\"*, \"Uma vez "
					  + "so\"): o save de antes com 80x loga com 50x e marcado; o que ja foi podado (e subiu de novo a 80x) fica com 80x; 30x fica 30x, marcado; "
					  + "e quem nasce agora ja vem marcado",
					  de80.Maestria == 50 && de80.Podada && jaPodado.Maestria == 80 && de30.Maestria == 30 && de30.Podada && novato.MaestriaPodada,
					  $"80x -> {de80.Maestria}x (marcado {de80.Podada}); ja podado 80x -> {jaPodado.Maestria}x; 30x -> {de30.Maestria}x (marcado {de30.Podada}); "
					  + $"novato marcado {novato.MaestriaPodada}");
		}
		finally
		{
			GravidadePoupaQuemRegeneraDeTeste = false;
			pl.Race = racaGuardada;
			f.Race = racaDaFichaGuardada;
			pl.Combate.Corpo.Regen = regenGuardado;
			PalcoGm(pl);
			_avisoDeEsmagamento.Remove(pl.Id);
		}
	}

	// =====================================================================
	// Y) O TETO DA MAESTRIA (o pedido 146)
	// =====================================================================
	/// <summary>
	/// *"Faça o limite de maestria q alguem pode ter na gravidade ser 300x, mas mantenha o cap de gravidade em si em 500x, assim sempre q for
	/// usar 500x o cara vai sofrer dano"*. Os numeros sao os do pedido, escritos aqui (a regua que lesse a constante aprovaria o mutante):
	///   Y1  num chao de 500x, de 299,9999x, cinco passes de ficha (`GravGain`) param a maestria em 300x;
	///   Y2  ...e cinquenta socos (`AttackGain`) tambem;
	///   Y3  a maquina de gravidade continua indo a 500x (o teto da acao "Ajustar gravidade");
	///   Y4  a 500x, dominando o teto (300x), um segundo de esmagamento tira vida -- de pe, abaixo dos degraus do pedido 143 -- com o aviso.
	/// </summary>
	private void OTetoDaMaestriaGm(ServerPlayer pl)
	{
		GD.Print("[gravmeta] -- Y) o teto da maestria (o pedido 146): ela para em 300x, a maquina vai a 500x, e a 500x sempre se toma dano --");
		PalcoGm(pl, 50_000);
		Fighter f = pl.Ficha;
		try
		{
			f.Planetgrav = 500;
			f.gravmult = 0;
			f.GravMastered = 299.9999;
			for (int i = 0; i < 5; i++) f.GravGain();
			double peloPasse = f.GravMastered;
			f.GravMastered = 299.9999;
			var soco = new Random(7);
			for (int i = 0; i < 50; i++) f.AttackGain(soco);
			double peloSoco = f.GravMastered;
			AfirmarGm("Y1. **A MAESTRIA PARA EM 300x** (*\"Faça o limite de maestria q alguem pode ter na gravidade ser 300x\"*): num chao de 500x, de "
					  + "299,9999x, cinco passes de ficha (`GravGain`) param em 300x",
					  Math.Abs(peloPasse - 300) < 1e-9, $"{peloPasse:0.######}x");
			AfirmarGm("Y2. ...e cinquenta socos (`AttackGain`) tambem param em 300x", Math.Abs(peloSoco - 300) < 1e-9, $"{peloSoco:0.######}x");
			AfirmarGm("Y3. **A MAQUINA CONTINUA EM 500x** (*\"mantenha o cap de gravidade em si em 500x\"*): o teto da acao \"Ajustar gravidade\"",
					  Jandirus.Core.Tech.Interacoes.TetoDeGravidade == 500, $"{Jandirus.Core.Tech.Interacoes.TetoDeGravidade}x");

			pl.Combate.Curar();
			f.Planetgrav = 500;
			f.GravMastered = 300;
			f.stamina = f.maxstamina;
			f.Statify();
			f.PowerLevel(agoraMs: NowMs());
			f.WeightTick();
			_avisoDeEsmagamento.Remove(pl.Id);
			double vidaAntes = f.HP;
			List<string> disse = Ouvir(TickDoEsmagamento);
			AfirmarGm("Y4. **E A 500x SEMPRE SE TOMA DANO** (*\"assim sempre q for usar 500x o cara vai sofrer dano\"*): dominando o teto (300x), um "
					  + "segundo de esmagamento num chao de 500x tira vida -- de pe -- e o aviso diz que e a gravidade",
					  EsmagadoAgora(pl) && f.HP < vidaAntes && !f.KO && disse.Any(s => s.Contains("seu corpo range sob a gravidade")),
					  $"vida {vidaAntes:0.###} -> {f.HP:0.###}; KO {f.KO}; disse \"{string.Join(" | ", disse)}\"");
		}
		finally
		{
			PalcoGm(pl);
			_avisoDeEsmagamento.Remove(pl.Id);
		}
	}

	// =====================================================================
	// Z) O NOVATO DA GRAVIDADE (o pedido 311)
	// =====================================================================
	/// <summary>
	/// *"Faca com q ganho de maestria de gravidade seja bem mais rapido quando for masterizar ate gravidade 10x, acima de 10x fica a velocidade
	/// lenta atual, e tb caso o jogador n tenha 10x masterizada ele n sofra tanto dano ao entrar nela, pq a galera ta levando HORAS pra
	/// masterizar 10x pq ficam morrendo, favorecendo saiyajins q nascem com 10x"*. O corpo da bancada (JOGADOR, de pe na Terra, sem peso) com o
	/// chao e a maestria escolhidos. Os numeros das reguas estao escritos aqui (a regua que lesse a constante aprovaria o mutante):
	///   Z1  dominando 1x num chao de 10x, o passe de ficha (`GravGain`) rende 10x o lento de hoje (a conta do DM / 3);
	///   Z2  ...e o soco (`AttackGain`) num chao de 4x tambem;
	///   Z3  o passo que cruza 10x (de 9,9999x num chao de 30x) volta ao lento no pedaco acima de 10x;
	///   Z4  o corte e estrito: dominando 10,0x o passe (num chao de 26x) e o soco (num de 21x) sao os de hoje, bit a bit;
	///   Z5  o dano por segundo do jogador num chao de 10x: 0,225 dominando 1x, 0,2 (2x), 0,175 (3x), 0,1665 (3,34x), 0,15 (4x), 0,125 (5x),
	///       0,075 (7x) e a conta do DM a 9x (0,0111);
	///   Z6  ...e o segundo de producao (`TickDoEsmagamento`) tira isso do nucleo (1x, 3x e 5x);
	///   Z7  dominando 1x num chao de 10x nao ha o nocaute na hora: o corpo continua de pe depois do segundo;
	///   Z8  acima de 10x nada muda: 11x dominando 1x e o nocaute na hora e 20 por segundo, com o aviso de que "nao vai aguentar"; 3x, 17;
	///   Z9  o peso continua a conta de sempre: 10x de chao dominando 5x e o peso a 3x do corpo, 2 por segundo -- jogador ou NPC;
	///   Z10 ...e fora da gravidade (1x), o peso a 2,5x, 1,125 -- jogador ou NPC;
	///   Z11 o NPC fica como estava: 20 / 17 / 0,5 dominando 1x / 3x / 5x num chao de 10x, o nocaute na hora a 1x -- e pelo segundo de producao;
	///   Z12 o Humano parado num chao de 10x desde 1x (cinco passes de ficha e um segundo de esmagamento por segundo) domina 10x em 486 s, sem
	///       cair nem morrer, com 47,28 de nucleo (eram ~81 min, e a morte em 5 s);
	///   Z13 o aviso de quem esta preso no chao de ate 10x diz que o corpo vai se acostumando e que ferido ele nao aguenta, e nao que ele
	///       "nao vai aguentar";
	///   Z14 ...e em ingles, pelo dicionario do disco;
	///   Z15 (guarda) dominando 10x num chao de 10x, nada: sem esmagamento, sem dano, sem nocaute e sem maestria a ganhar;
	///   Z16 o chao de ate 10x e o TOTAL: na Terra (1x) com a maquina em 9 (10x) o alivio vale (0,225, de pe); com ela em 10 (11x), nao (cai na
	///       hora e perde 20);
	///   Z17 caido (nocauteado, o nucleo a 19,9) num chao de 10x, parado como na Z12: dominando 3x morre aos 140 s; dominando 5x domina 10x
	///       aos 270 s, ainda no chao, com 4,90 de nucleo -- a gravidade continua letal pra quem cai dominando pouco.
	/// </summary>
	private void ONovatoDaGravidadeGm(ServerPlayer pl)
	{
		GD.Print("[gravmeta] -- Z) o novato da gravidade (o pedido 311): ate 10x a maestria sobe 10x mais depressa e a gravidade fere devagar o "
				 + "jogador que nao domina 10x; acima de 10x, no peso e no NPC, nada muda --");
		Fighter f = pl.Ficha;
		// O CORPO DA BANCADA de pe na Terra, inteiro, sem peso e sem briga, com o planeta `g`, a maquina em `maquina` (desligada, se nada for
		// dito) e a maestria `m`
		void PorZ(double g, double m, double maquina = 0)
		{
			PalcoGm(pl, 50_000);
			f.Planetgrav = g;
			f.gravmult = maquina;
			f.GravMastered = m;
			f.stamina = f.maxstamina;
			f.Statify();
			f.PowerLevel(agoraMs: NowMs());
			f.WeightTick();
			_avisoDeEsmagamento.Remove(pl.Id);
		}
		// a vida que conta: a do NUCLEO (a pior entre a cabeca, o torso e o abdomen -- a barra VIDA do HUD, o pedido 127)
		static double Nucleo(ServerPlayer quem) =>
			Jandirus.Core.Combat.Body.VidaQueDerruba(quem.Combate.Corpo.Partes.Select(p => (p.Nome, p.Vida, p.Decepado))) ?? -1;
		// O PASSO LENTO DE HOJE (a conta do DM dividida por 3, o pedido 143), escrito aqui
		double PasseLento(double g) => (0.001 + GainKnobs.BPTickDoDm * 10 * g * f.GravMod * GainKnobs.GlobalGravGain * 0.02) / 3;
		double SocoLento(double g) => 0.00001 * g * f.GravMod * GainKnobs.GlobalGravGain / 3;
		static bool Disse(List<string> falas, string trecho) => falas.Any(s => s.Contains(trecho, StringComparison.OrdinalIgnoreCase));

		try
		{
			PorZ(10, 1);
			AfirmarGm("(montagem) o corpo da bancada e jogador, de pe e sem peso, com o modificador de gravidade 1 (o Humano)",
					  EhJogador(pl) && !f.KO && !f.dead && f.Weighted == 0 && f.weight_ratio == 0 && f.GravMod == 1,
					  $"jogador {EhJogador(pl)}; KO {f.KO}; morto {f.dead}; peso {f.Weighted}/{f.weight_ratio:0.##}; GravMod {f.GravMod}");

			// ---- Z1/Z2) abaixo de 10x de maestria: o passe e o soco valem 10x o lento de hoje
			f.GravGain();
			double passe = f.GravMastered - 1;
			AfirmarGm("Z1. **ATE 10x A MAESTRIA SOBE 10x MAIS DEPRESSA**: dominando 1x num chao de 10x, um passe de ficha (`GravGain`) rende 10x o lento "
					  + "de hoje (a conta do DM / 3) -- *\"seja bem mais rapido quando for masterizar ate gravidade 10x\"*",
					  Math.Abs(passe / PasseLento(10) - 10) < 1e-9, $"+{passe:0.##########} (lento {PasseLento(10):0.##########}; {passe / PasseLento(10):0.######}x)");
			PorZ(4, 1);
			f.AttackGain(new Random(5));
			double soco = f.GravMastered - 1;
			AfirmarGm("Z2. **...E O SOCO TAMBEM**: dominando 1x num chao de 4x (o limite do treino), um soco (`AttackGain`) rende 10x o lento de hoje",
					  Math.Abs(soco / SocoLento(4) - 10) < 1e-9, $"+{soco:0.############} (lento {SocoLento(4):0.############}; {soco / SocoLento(4):0.######}x)");

			// ---- Z3) o passo que cruza 10x: o pedaco de cima volta ao lento
			PorZ(30, 9.9999);
			double rapida = 9.9999 + PasseLento(30) * 10;
			f.GravGain();
			double cruzou = f.GravMastered;
			AfirmarGm("Z3. **O PASSO QUE CRUZA 10x VOLTA AO LENTO**: de 9,9999x num chao de 30x, o pedaco do passe rapido que passa de 10x vale o lento "
					  + "(dividido por 10) -- *\"acima de 10x fica a velocidade lenta atual\"*",
					  Math.Abs(cruzou - (10 + (rapida - 10) / 10)) < 1e-12 && cruzou > 10 && cruzou < rapida - 1e-6,
					  $"{cruzou:0.############}x (o passo rapido inteiro daria {rapida:0.############}x)");

			// ---- Z4) o corte e estrito: quem domina 10,0x ja anda no lento, bit a bit
			PorZ(26, 10);
			f.GravGain();
			double passeDe10 = f.GravMastered;
			PorZ(21, 10);
			f.AttackGain(new Random(5));
			double socoDe10 = f.GravMastered;
			AfirmarGm("Z4. **O CORTE E ESTRITO**: dominando 10,0x o passe (num chao de 26x) e o soco (num de 21x) sao os lentos de hoje, bit a bit",
					  passeDe10 == 10 + PasseLento(26) && socoDe10 == Math.Min(10 + SocoLento(21), 300),
					  $"passe {passeDe10:R} (lento {10 + PasseLento(26):R}); soco {socoDe10:R} (lento {10 + SocoLento(21):R})");

			// ---- Z5) a conta do dano do jogador num chao de 10x, pela maestria
			double[] maestrias = [1, 2, 3, 3.34, 4, 5, 7, 9];
			double[] esperados = [0.225, 0.2, 0.175, 0.1665, 0.15, 0.125, 0.075, 0.1 * (10.0 / 9 - 1)];
			var danos = new List<double>();
			PorZ(10, 1);
			foreach (double mm in maestrias)
			{
				f.GravMastered = mm;
				danos.Add(Esmagamento.DanoPorSegundo(f, deJogador: true));
			}
			AfirmarGm("Z5. **NUM CHAO DE 10x QUEM NAO DOMINA 10x SOFRE BEM MENOS**: o jogador toma 0,225 por segundo dominando 1x (eram 20), 0,2 (2x), "
					  + "0,175 (3x), 0,1665 (3,34x), 0,15 (4x), 0,125 (5x), 0,075 (7x) e a conta do DM a 9x -- *\"caso o jogador n tenha 10x masterizada "
					  + "ele n sofra tanto dano ao entrar nela\"*",
					  danos.Select((d, k) => Math.Abs(d - esperados[k]) < 1e-9).All(b => b),
					  string.Join(" ", danos.Select((d, k) => $"{maestrias[k]}x:{d:0.######}")));

			// ---- Z6) ...pelo segundo de producao: o nucleo perde isso
			double[] maestriasDoTique = [1, 3, 5];
			double[] perdas = [0.225, 0.175, 0.125];
			var perdeu = new List<double>();
			foreach (double mm in maestriasDoTique)
			{
				PorZ(10, mm);
				double antes = Nucleo(pl);
				Ouvir(TickDoEsmagamento);
				perdeu.Add(antes - Nucleo(pl));
			}
			AfirmarGm("Z6. **...PELO SEGUNDO DE PRODUCAO**: o `TickDoEsmagamento` tira do nucleo 0,225 (1x), 0,175 (3x) e 0,125 (5x) num chao de 10x",
					  perdeu.Select((d, k) => Math.Abs(d - perdas[k]) < 1e-9).All(b => b),
					  string.Join(" ", perdeu.Select((d, k) => $"{maestriasDoTique[k]}x:-{d:0.######}")));

			// ---- Z7) sem o nocaute na hora (as falas ficam pra Z13 e Z14)
			PorZ(10, 1);
			bool nocauteiaNaHora = Esmagamento.NocauteiaNaHora(f, deJogador: true);
			List<string> falasDoNovato = Ouvir(TickDoEsmagamento);
			AfirmarGm("Z7. **SEM O NOCAUTE NA HORA**: dominando 1x num chao de 10x (a razao 10, acima dos 5x do pedido 143) o jogador continua de pe "
					  + "depois de um segundo de esmagamento -- *\"pq ficam morrendo\"*",
					  !nocauteiaNaHora && !f.KO && !f.dead, $"nocauteia na hora {nocauteiaNaHora}; KO {f.KO}; morto {f.dead}");

			// ---- Z8) acima de 10x nada muda
			PorZ(11, 1);
			double danoDe11 = Esmagamento.DanoPorSegundo(f, deJogador: true);
			bool nocauteDe11 = Esmagamento.NocauteiaNaHora(f, deJogador: true);
			double nucleoDe11 = Nucleo(pl);
			List<string> falasDe11 = Ouvir(TickDoEsmagamento);
			bool caiuEm11 = f.KO;
			double perdeuEm11 = nucleoDe11 - Nucleo(pl);
			PorZ(11, 3);
			double danoDe11Com3 = Esmagamento.DanoPorSegundo(f, deJogador: true);
			bool nocauteDe11Com3 = Esmagamento.NocauteiaNaHora(f, deJogador: true);
			AfirmarGm("Z8. **ACIMA DE 10x NADA MUDA**: num chao de 11x o jogador que domina 1x cai na hora e perde 20 por segundo, com o aviso de que o "
					  + "corpo nao vai aguentar; dominando 3x, 17 por segundo, sem o nocaute na hora -- *\"acima de 10x fica\"* como estava",
					  danoDe11 == 20 && nocauteDe11 && caiuEm11 && Math.Abs(perdeuEm11 - 20) < 1e-9 && Disse(falasDe11, "Saia daqui AGORA ou ele não vai aguentar")
					  && danoDe11Com3 == 17 && !nocauteDe11Com3,
					  $"1x: {danoDe11:0.###}/s, nocaute na hora {nocauteDe11}, KO {caiuEm11}, nucleo -{perdeuEm11:0.###}; 3x: {danoDe11Com3:0.###}/s, nocaute "
					  + $"na hora {nocauteDe11Com3}; disse \"{string.Join(" | ", falasDe11)}\"");

			// ---- Z9/Z10) o peso continua a conta de sempre, de jogador ou de NPC
			PorZ(10, 5);
			f.weight_ratio = 3;
			double pesoNaZonaJ = Esmagamento.DanoPorSegundo(f, deJogador: true), pesoNaZonaN = Esmagamento.DanoPorSegundo(f, deJogador: false);
			f.WeightTick();
			AfirmarGm("Z9. **O PESO FICA COMO ESTAVA**: num chao de 10x dominando 5x, com o peso a 3x o corpo, 2 por segundo -- jogador ou NPC",
					  Math.Abs(pesoNaZonaJ - 2) < 1e-9 && Math.Abs(pesoNaZonaN - 2) < 1e-9, $"jogador {pesoNaZonaJ:0.######}; NPC {pesoNaZonaN:0.######}");
			PorZ(1, 1);
			f.weight_ratio = 2.5;
			double pesoForaJ = Esmagamento.DanoPorSegundo(f, deJogador: true), pesoForaN = Esmagamento.DanoPorSegundo(f, deJogador: false);
			f.WeightTick();
			AfirmarGm("Z10. **...E FORA DA GRAVIDADE**: num chao de 1x, com o peso a 2,5x o corpo, 1,125 por segundo -- jogador ou NPC",
					  Math.Abs(pesoForaJ - 1.125) < 1e-9 && Math.Abs(pesoForaN - 1.125) < 1e-9, $"jogador {pesoForaJ:0.######}; NPC {pesoForaN:0.######}");

			// ---- Z11) o NPC fica como estava: a conta pura e o segundo de producao num corpo forjado
			var doNpc = new List<(double Dano, bool NaHora)>();
			foreach (double mm in maestriasDoTique)
			{
				PorZ(10, mm);
				doNpc.Add((Esmagamento.DanoPorSegundo(f, deJogador: false), Esmagamento.NocauteiaNaHora(f, deJogador: false)));
			}
			PorZ(1, 1);
			ServerPlayer npc = Forjar("Npc311", CorredorLivre(2), 50_000);
			npc.Ficha.Planetgrav = 10;
			npc.Ficha.gravmult = 0;
			npc.Ficha.GravMastered = 1;
			double nucleoDoNpc = Nucleo(npc);
			Ouvir(TickDoEsmagamento);
			bool npcCaiu = npc.Ficha.KO, npcEhJogador = EhJogador(npc);
			double npcPerdeu = nucleoDoNpc - Nucleo(npc);
			npc.Ficha.Planetgrav = 1;
			LimparTudoDaBancada();
			AfirmarGm("Z11. **O NPC FICA COMO ESTAVA**: num chao de 10x, 20 / 17 / 0,5 por segundo dominando 1x / 3x / 5x, com o nocaute na hora a 1x; e "
					  + "o corpo forjado (NPC) dominando 1x cai no segundo de producao e perde 20",
					  doNpc[0] == (20, true) && doNpc[1] == (17, false) && doNpc[2] == (0.5, false) && npcCaiu && !npcEhJogador && Math.Abs(npcPerdeu - 20) < 1e-9,
					  $"{string.Join(" ", doNpc.Select((d, k) => $"{maestriasDoTique[k]}x:{d.Dano:0.###}/{(d.NaHora ? "na hora" : "de pe")}"))}; forjado: "
					  + $"jogador {npcEhJogador}, KO {npcCaiu}, nucleo -{npcPerdeu:0.###}");

			// ---- Z12) o Humano parado num chao de 10x desde 1x: cinco passes de ficha e um segundo de esmagamento por segundo
			PorZ(10, 1);
			int segundos = 0;
			bool caiu = false;
			while (f.GravMastered < 10 && segundos < 1200 && !f.dead && !caiu)
			{
				for (int passo = 0; passo < 5; passo++) f.GravGain();
				Ouvir(TickDoEsmagamento);
				segundos++;
				caiu = f.KO;
			}
			double nucleoNo10 = Nucleo(pl);
			AfirmarGm("Z12. **PARADO EM 10x, DOMINA 10x EM 486 s SEM CAIR**: o Humano num chao de 10x desde 1x (eram ~81 min, e a morte em 5 s) -- "
					  + "*\"a galera ta levando HORAS pra masterizar 10x pq ficam morrendo\"*",
					  f.GravMastered == 10 && !caiu && !f.dead && segundos == 486 && Math.Abs(nucleoNo10 - 47.28268804091637) < 1e-6,
					  $"{segundos} s; maestria {f.GravMastered:0.######}x; KO {caiu}; morto {f.dead}; nucleo {nucleoNo10:0.######}");

			// ---- Z13/Z14) o aviso do novato, em portugues e em ingles
			AfirmarGm("Z13. **O AVISO DIZ QUE O CORPO SE ACOSTUMA**: preso num chao de 10x dominando 1x, o jogador le que o corpo vai se acostumando e "
					  + "que ferido ele nao aguenta, e nao que ele nao vai aguentar",
					  Disse(falasDoNovato, "o corpo vai se acostumando, mas ferido ele não aguenta") && !Disse(falasDoNovato, "não vai aguentar"),
					  $"disse \"{string.Join(" | ", falasDoNovato)}\"");
			var ingles = Jandirus.Core.Lingua.Tradutor.DoJson(Godot.FileAccess.GetFileAsString("res://Assets/Data/lingua-en.json"));
			string frase = falasDoNovato.FirstOrDefault(fala => fala.StartsWith("A GRAVIDADE ESTÁ ESMAGANDO", StringComparison.Ordinal)) ?? "";
			string emIngles = frase.Length > 0 ? ingles.Traduzir(frase) : "";
			AfirmarGm("Z14. **...E EM INGLES**: o dicionario do disco (`lingua-en.json`) traduz o aviso novo do novato",
					  emIngles.Contains("getting used to it, but wounded") && emIngles != frase && !ingles.ParecePortugues(emIngles),
					  $"\"{frase}\" -> \"{emIngles}\"");

			// ---- Z15) a guarda: quem domina 10x num chao de 10x
			PorZ(10, 10);
			bool esmagadoEm10 = EsmagadoAgora(pl);
			double danoEm10J = Esmagamento.DanoPorSegundo(f, deJogador: true), danoEm10N = Esmagamento.DanoPorSegundo(f, deJogador: false);
			bool nocauteEm10 = Esmagamento.NocauteiaNaHora(f, deJogador: true) || Esmagamento.NocauteiaNaHora(f, deJogador: false);
			double nucleoEm10 = Nucleo(pl);
			Ouvir(TickDoEsmagamento);
			double nucleoDepois = Nucleo(pl);
			f.GravGain();
			AfirmarGm("Z15. (guarda) dominando 10x num chao de 10x nada acontece: sem esmagamento, sem dano (jogador ou NPC), sem nocaute, o segundo de "
					  + "producao nao tira vida e o passe de ficha nao sobe a maestria",
					  !esmagadoEm10 && danoEm10J == 0 && danoEm10N == 0 && !nocauteEm10 && nucleoDepois == nucleoEm10 && f.GravMastered == 10,
					  $"esmagado {esmagadoEm10}; dano {danoEm10J}/{danoEm10N}; nocaute {nocauteEm10}; nucleo {nucleoEm10:0.###} -> {nucleoDepois:0.###}; "
					  + $"maestria {f.GravMastered:0.######}x");

			// ---- Z16) o chao de ate 10x e o TOTAL, planeta mais maquina: a Terra (1x) com a maquina em 9 e em 10
			PorZ(1, 1, maquina: 9);
			double nucleoEm10Total = Nucleo(pl);
			Ouvir(TickDoEsmagamento);
			bool caiuEm10Total = f.KO;
			double perdeuEm10Total = nucleoEm10Total - Nucleo(pl);
			PorZ(1, 1, maquina: 10);
			double nucleoEm11Total = Nucleo(pl);
			Ouvir(TickDoEsmagamento);
			bool caiuEm11Total = f.KO;
			double perdeuEm11Total = nucleoEm11Total - Nucleo(pl);
			AfirmarGm("Z16. **O CHAO DE ATE 10x E O TOTAL, PLANETA MAIS MAQUINA**: na Terra (1x) com a maquina em 9 (10x) o jogador que domina 1x perde "
					  + "0,225 do nucleo e continua de pe; com a maquina em 10 (11x) cai na hora e perde 20",
					  !caiuEm10Total && Math.Abs(perdeuEm10Total - 0.225) < 1e-9 && caiuEm11Total && Math.Abs(perdeuEm11Total - 20) < 1e-9,
					  $"10x: KO {caiuEm10Total}, nucleo -{perdeuEm10Total:0.######}; 11x: KO {caiuEm11Total}, nucleo -{perdeuEm11Total:0.###}");

			// ---- Z17) caido num chao de 10x (nocauteado por luta, o nucleo a 19,9), parado: cinco passes e um segundo por segundo, como a Z12
			(bool Morreu, int Segundos, double NoFim) Caido(double m)
			{
				PorZ(10, m);
				foreach (Jandirus.Core.Combat.BodyPart parte in pl.Combate.Corpo.Partes) parte.Vida = 19.9;
				pl.Combate.SincronizarVida();
				pl.Combate.Nocautear(Jandirus.Core.Combat.MeleeResolver.TetoDoNocaute, porVital: true);
				int seg = 0;
				while (f.GravMastered < 10 && seg < 600 && !f.dead)
				{
					for (int passo = 0; passo < 5; passo++) f.GravGain();
					Ouvir(TickDoEsmagamento);
					seg++;
				}
				return (f.dead, seg, Nucleo(pl));
			}
			var caidoDe3 = Caido(3);
			var caidoDe5 = Caido(5);
			bool de5NoChao = f.KO;
			AfirmarGm("Z17. **CAIDO, A GRAVIDADE CONTINUA LETAL PRA QUEM DOMINA POUCO**: nocauteado (o nucleo a 19,9) num chao de 10x, o jogador que "
					  + "domina 3x morre aos 140 s; o que domina 5x chega a dominar 10x aos 270 s, ainda no chao, com 4,90 de nucleo",
					  caidoDe3.Morreu && caidoDe3.Segundos == 140 && !caidoDe5.Morreu && de5NoChao && caidoDe5.Segundos == 270 && f.GravMastered == 10
					  && Math.Abs(caidoDe5.NoFim - 4.902543392053093) < 1e-6,
					  $"3x: morto {caidoDe3.Morreu} aos {caidoDe3.Segundos} s; 5x: morto {caidoDe5.Morreu} aos {caidoDe5.Segundos} s, KO {de5NoChao}, "
					  + $"maestria {f.GravMastered:0.######}x, nucleo {caidoDe5.NoFim:0.######}");
		}
		finally
		{
			PalcoGm(pl);
			_avisoDeEsmagamento.Remove(pl.Id);
			LimparTudoDaBancada();
		}
	}
}
