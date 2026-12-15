using Godot;
using Jandirus.Core.Items;
using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--pesosteste` -- OS PESOS COM ESTADO E A GRAVIDADE COM PESO (dono, 2026-10-18):
///   * *"tem um bug q quando vc tem 2 itens do mesmo tipo no inventario o jogo acha q os dois sao o mesmo item"*, *"fiz um peso pra um amigo e
///     quando fui dropar veio com o mesmo peso do meu ate o icone, meio q clona o item"*, *"mas quando ele pega ele mostra 50kg"*;
///   * *"usar peso na gravidade aparentemente n ta deixando a gravidade ser masterizada, mas n temos certeza, investigue e resolva caso tenha
///     um problema real"*.
///
/// Um cliente cru entra pela porta (a maestria de gravidade e de JOGADOR), e cada familia mede pela porta de PRODUCAO, com o contra-exemplo:
///   I. O PESO E UM ITEM -- dois pesos na mesma mochila, um melhorado e com arte, o outro de fabrica: dois nomes, dois maximos, duas artes;
///      o "ajustar" veste o clicado; o largado cai com a cara DELE; o amigo pega o MESMO peso (o maximo e a arte vao junto). Contra:
///      `PesoDeTreino.EstadoForaDoIdDeTeste` (o item sem estado -- o jogo de antes, em que tudo morava na ficha).
///   M. A MIGRACAO -- o save de antes (o maximo e a arte na ficha) entra com os pesos de fabrica levando o que a ficha tinha, o vestido
///      continua vestido, e os campos da ficha zeram; o save sem nada fica como estava.
///   G. A GRAVIDADE COM PESO -- numa gravidade 4x acima da maestria (10x contra 2,5: o limite em que ainda se treina, o pedido 117), com o
///      peso no teto do ganho (8x), o treino cansa em segundos
///      (o vigor pelo QUADRADO do peso, `Train.dm:88`) -- e a maestria sobe do mesmo jeito, a cada passe, como no DM. E parado tambem. Contra:
///      `MaestriaSoNoTreinoDeTeste` (a maestria so no passe do treino -- o jogo de antes, em que o peso a travava).
///   A. O GANHO AUTOMATICO (2026-12-11, o pedido 361) -- o peso acompanha o ganho escolhido: o "auto" da mochila veste nele; o passe do
///      treino e a troca de zona o refazem na gravidade nova; sem alcancar, fica no 100%; o que o peso nao alcanca e recusado; a mao
///      desliga e o "tirar" nao; o save e a ficha lenta levam o ganho; o desmaio desliga o automatico (uma vez, com uma linha no chat, e o
///      peso fica como esta), e de pe nada veste de novo. Contra-exemplos: os mutantes do pedido 361.
/// </summary>
public sealed partial class GameServer
{
	private const string ContaDaBancadaDosPesos = "bancada_pesos_ag";

	private bool _pesosRodando, _pesosJaRodou;
	private int _pesosOk, _pesosFalhou;

	private void AfirmarPesos(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _pesosOk++; GD.Print($"[pesos]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _pesosFalhou++; GD.PrintErr($"[pesos]   FALHA {nome}   [{detalhe}]"); }
	}

	public void RodarBancadaDosPesos(int porta)
	{
		if (_pesosRodando || _pesosJaRodou) return;
		_pesosRodando = _pesosJaRodou = true;
		_pesosOk = _pesosFalhou = 0;
		_pjProximoCorredor = 8;
		_pjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDeProjetil);
		GD.Print("[pesos] ================ OS PESOS COM ESTADO E A GRAVIDADE COM PESO (dono, 2026-10-18) ================");

		var cli = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, cli);
		List<Largado> chao = LargadosDe(ZonaDaBancadaDeProjetil.Hash);
		List<Largado> chaoDeAntes = [.. chao];
		try
		{
			ServerPlayer? pl = mesa.EntraNoMundo(cli, ContaDaBancadaDosPesos, "Halterofilista");
			AfirmarPesos("(montagem) o cliente entra pela porta e e jogador; a Terra tem mapa; ha catalogo de aparencia",
					  pl != null && EhJogador(pl) && _pjMapa != null && _visual != null);
			if (pl == null || _pjMapa == null || _visual == null) return;
			if (pl.Zone.Hash != ZonaDaBancadaDeProjetil.Hash) MoveToZone(pl.Id, ZonaDaBancadaDeProjetil, PontoDeNascimento(ZonaDaBancadaDeProjetil));

			OPesoEUmItem(chao);
			AMigracaoDosPesos();
			AGravidadeComPeso(pl);
			AOPesoNoMultiplicador(pl);   // (2026-12-11, o pedido 361)
		}
		catch (Exception e)
		{
			AfirmarPesos("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			PesoDeTreino.EstadoForaDoIdDeTeste = false;
			MaestriaSoNoTreinoDeTeste = false;
			chao.Clear();
			chao.AddRange(chaoDeAntes);
			LimparTudoDaBancada();
			mesa.Fecha();
			if (_store != null)
				try
				{
					string caminho = System.IO.Path.Combine(_store.Pasta, ContaDaBancadaDosPesos + ".json");
					if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
				}
				catch (Exception e) { GD.PushWarning($"[pesos] nao apaguei '{ContaDaBancadaDosPesos}': {e.Message}"); }
			_pesosRodando = false;
			GD.Print($"[pesos] ================ {_pesosOk} OK, {_pesosFalhou} FALHA(S) ================");
		}
	}

	// =====================================================================
	// I) O PESO E UM ITEM
	// =====================================================================
	private void OPesoEUmItem(List<Largado> chao)
	{
		GD.Print("[pesos] -- I) cada peso e um item: dois pesos, dois maximos, duas artes; o que cai e o que se pega e o MESMO peso --");
		string arte = PesoDeTreino.Escolhiveis(_visual!).Find(e => e.Nome != PesoDeTreino.ArtePadrao).Nome ?? "";

		// A CENA DO DONO: ele fabrica dois pesos, melhora o DELE duas vezes, da uma arte a ele e o veste; o outro (o do amigo) fica de fabrica
		// e e largado no chao; o amigo o pega. Tudo pela porta de producao (`item_*`, o `chao_pegar`).
		(string Meu, string DoAmigo, string NomeMeu, string NomeDoAmigo, string Vestido, string NoChao, string ArteNoChao, string Pegou) Cena()
		{
			chao.Clear();
			Vec2 aqui = TerraFirmeG12(6);
			ServerPlayer eu = ForjarV2("Ferreiro", aqui, 50_000);
			ServerPlayer amigo = ForjarV2("Amigo", aqui + new Vec2(ZoneCollision.TileSize, 0), 50_000);
			eu.Mochila.Guardar(CatalogoDeItens.Pesos, 2);
			eu.Ficha.Zeni = 1_000_000;
			string meu = eu.Mochila.Pilhas[0].Id;
			ComandoDeItem(eu, "item_melhorar", meu);
			meu = eu.Mochila.Pilhas[0].Id;
			ComandoDeItem(eu, "item_melhorar", meu);
			meu = eu.Mochila.Pilhas[0].Id;
			ComandoDeItem(eu, $"item_{PesoDeTreino.AcaoArte}", $"{meu}/{arte}");
			meu = eu.Mochila.Pilhas[0].Id;
			ComandoDeItem(eu, "item_ajustar", $"{meu}/50");
			string doAmigo = eu.Mochila.Pilhas[1].Id;
			string nomeMeu = CatalogoDeItens.Get(meu)?.Nome ?? "", nomeDoAmigo = CatalogoDeItens.Get(doAmigo)?.Nome ?? "";

			ComandoDeItem(eu, "item_largar", doAmigo);
			Largado? noChao = chao.FindLast(l => PesoDeTreino.EhPeso(l.Item));
			Verbo(amigo, Chao.VerboPegar, "");
			string pegou = amigo.Mochila.Pilhas.Find(p => PesoDeTreino.EhPeso(p.Id)).Id ?? "";
			var r = (meu, doAmigo, nomeMeu, nomeDoAmigo, eu.Ficha.pesoVestido, noChao?.Item ?? "", noChao?.Arte ?? "", pegou);
			RemoverNpc(eu);
			RemoverNpc(amigo);
			return r;
		}

		var c = Cena();
		AfirmarPesos("**DOIS PESOS, DOIS ITENS** (*\"quando vc tem 2 itens do mesmo tipo no inventario o jogo acha q os dois sao o mesmo item\"*): o "
				  + "melhorado leva o maximo dele (200 kg) e a arte dele no id, e o outro continua o de fabrica -- dois nomes na mochila",
				  c.Meu == PesoDeTreino.IdDe(200, arte) && c.DoAmigo == CatalogoDeItens.Pesos && c.NomeMeu != c.NomeDoAmigo
				  && c.NomeMeu.Contains("200 kg") && c.NomeDoAmigo.Contains("50 kg"),
				  $"o meu '{c.Meu}' ({c.NomeMeu}); o do amigo '{c.DoAmigo}' ({c.NomeDoAmigo})");
		AfirmarPesos("...o \"ajustar\" veste o CLICADO (o id dele vai pra ficha), e e o maximo dele que conta", c.Vestido == c.Meu, $"vestido '{c.Vestido}'");
		AfirmarPesos("**O PESO DO AMIGO CAI COM A CARA DELE** (*\"veio com o mesmo peso do meu ate o icone\"*): o largado e o de fabrica, sem a arte "
				  + "do meu -- e o amigo pega o MESMO peso (*\"quando ele pega ele mostra 50kg\"*: agora e porque ele E de 50 kg)",
				  c.NoChao == CatalogoDeItens.Pesos && c.ArteNoChao.Length == 0 && c.Pegou == CatalogoDeItens.Pesos,
				  $"no chao '{c.NoChao}' com arte '{c.ArteNoChao}'; o amigo pegou '{c.Pegou}'");

		// E O MELHORADO, dado de presente: vai com o maximo e a arte
		chao.Clear();
		Vec2 la = TerraFirmeG12(6);
		ServerPlayer doador = ForjarV2("Doador", la, 50_000);
		ServerPlayer ganhou = ForjarV2("Presenteado", la + new Vec2(ZoneCollision.TileSize, 0), 50_000);
		string presente = PesoDeTreino.IdDe(800, arte);
		doador.Mochila.Guardar(presente);
		ComandoDeItem(doador, "item_largar", presente);
		Largado? caiu = chao.FindLast(l => PesoDeTreino.EhPeso(l.Item));
		Verbo(ganhou, Chao.VerboPegar, "");
		string recebido = ganhou.Mochila.Pilhas.Find(p => PesoDeTreino.EhPeso(p.Id)).Id ?? "";
		AfirmarPesos("...e o peso MELHORADO dado de presente vai inteiro: cai com a arte DELE e chega com os 800 kg e a arte -- a melhoria paga "
				  + "nao fica pra tras", caiu?.Arte == PesoDeTreino.Folha(arte, _visual) && recebido == presente
				  && PesoDeTreino.MaximoDe(recebido) == 800 && PesoDeTreino.ArteDe(recebido) == arte,
				  $"no chao '{caiu?.Item}' ('{caiu?.Arte}'); recebeu '{recebido}'");
		RemoverNpc(doador);
		RemoverNpc(ganhou);

		PesoDeTreino.EstadoForaDoIdDeTeste = true;
		(string Meu, string DoAmigo, string NomeMeu, string NomeDoAmigo, string Vestido, string NoChao, string ArteNoChao, string Pegou) semEstado;
		try { semEstado = Cena(); }
		finally { PesoDeTreino.EstadoForaDoIdDeTeste = false; }
		AfirmarPesos("(defeito injetado: o item sem estado, o jogo de antes) os dois pesos sao o MESMO item -- o mesmo nome, e a melhoria nao "
				  + "fica em nenhum dos dois -- e a regua de cima REPROVA",
				  semEstado.Meu == CatalogoDeItens.Pesos && semEstado.DoAmigo == CatalogoDeItens.Pesos && semEstado.NomeMeu == semEstado.NomeDoAmigo,
				  $"o meu '{semEstado.Meu}', o do amigo '{semEstado.DoAmigo}'");
		chao.Clear();
	}

	// =====================================================================
	// M) A MIGRACAO DO SAVE DE ANTES
	// =====================================================================
	private void AMigracaoDosPesos()
	{
		GD.Print("[pesos] -- M) o save de antes: o maximo e a arte da ficha vao pros pesos de fabrica da mochila --");
		string arte = PesoDeTreino.Escolhiveis(_visual!).Find(e => e.Nome != PesoDeTreino.ArtePadrao).Nome ?? "";

		(List<string> Mochila, string Vestido, double MaxNaFicha, string ArteNaFicha, double Weighted) Carregar(double max, string arteDaFicha, double weighted)
		{
			var mochila = new Inventario();
			mochila.Guardar(CatalogoDeItens.Pesos, 2);
			mochila.Guardar(CatalogoDeItens.Maca, 3);
			var s = new CharacterSave
			{
				Nome = "Veterano", Raca = "Human", Mochila = mochila,
				Ficha = new Fighter { Race = "Human", BP = 10_000, pesoMaximoKg = max, pesoArte = arteDaFicha, Weighted = weighted },
			};
			var corpo = new ServerPlayer { Id = 0, Name = "Veterano" };
			AccountStore.ParaJogador(s, corpo);
			return ([.. corpo.Mochila.Pilhas.Select(p => p.Id)], corpo.Ficha.pesoVestido, corpo.Ficha.pesoMaximoKg, corpo.Ficha.pesoArte, corpo.Ficha.Weighted);
		}

		var velho = Carregar(400, arte, 120);
		string esperado = PesoDeTreino.IdDe(400, arte);
		AfirmarPesos("**O SAVE DE ANTES ENTRA COM OS PESOS DELE**: o maximo (400 kg) e a arte que moravam na ficha vao pros dois pesos de fabrica "
				  + "da mochila, o vestido continua vestido (com um deles), e os campos da ficha zeram -- a migracao roda uma vez",
				  velho.Mochila.Count(i => i == esperado) == 2 && velho.Vestido == esperado && velho.MaxNaFicha == 0 && velho.ArteNaFicha.Length == 0
				  && Math.Abs(velho.Weighted - 120) < 1e-9,
				  $"mochila [{string.Join(", ", velho.Mochila)}]; vestido '{velho.Vestido}'; ficha {velho.MaxNaFicha} / '{velho.ArteNaFicha}'");

		var nada = Carregar(0, "", 0);
		AfirmarPesos("...e o save sem nada pago fica como estava: os pesos de fabrica, nada vestido",
				  nada.Mochila.Count(i => i == CatalogoDeItens.Pesos) == 2 && nada.Vestido.Length == 0, $"mochila [{string.Join(", ", nada.Mochila)}]");
	}

	// =====================================================================
	// G) A GRAVIDADE COM PESO
	// =====================================================================
	private void AGravidadeComPeso(ServerPlayer pl)
	{
		GD.Print("[pesos] -- G) a gravidade com peso: o treino cansa em segundos, e a maestria sobe a cada passe do mesmo jeito --");
		Fighter f = pl.Ficha;
		double maestriaGuardada = f.GravMastered, gravGuardada = f.Planetgrav, gmultGuardado = f.gravmult;

		// UM PASSE DE FICHA (o `Treinar` de producao, 5 Hz) por vez, `passes` vezes, numa gravidade 10x com a maestria em 2,5 -- a razao 4, o
		// limite em que ainda se treina (2026-10-27, o pedido 117: acima de 4x a maestria nem se treina; com 1, o treino cairia no primeiro
		// passe pela GRAVIDADE e a familia mediria outra coisa). Devolve quanto
		// a maestria subiu, e em quantos passes o treino ainda estava ligado.
		(double Subiu, int Treinando) Passes(int passes, bool treinar, bool comPeso)
		{
			f.Planetgrav = 10;
			f.gravmult = 0;
			f.GravMastered = 2.5;
			pl.Combate.LutandoDeVerdade = pl.Combate.EmCombate = pl.Combate.BrigandoComAlguem = 0;
			f.IsInFight = false;
			f.Tick(agoraMs: NowMs());
			string pesos = PesoDeTreino.IdDe(f.weight_cap_hw * GainKnobs.WeightItemCapMult, "");
			pl.Mochila.Guardar(pesos);
			// (2026-10-23) 35%, e nao 100%: a 10x o "100" e 20x o limite do corpo, e acima de 8x nem se treina mais (dono, `Fighter.PesoDemaisPraTreinar`)
			// -- o treino cairia no primeiro passe. 35% e 7x: o `weight` no teto (8x), o mesmo cansaco do 100% de antes.
			if (comPeso) AjustarPeso(pl, pesos, "35");
			f.stamina = f.maxstamina;
			f.train = treinar;
			f.med = false;
			double antes = f.GravMastered;
			int treinando = 0;
			for (int i = 0; i < passes; i++)
			{
				Treinar(pl);
				if (f.train) treinando++;
			}
			double subiu = f.GravMastered - antes;
			f.train = false;
			AjustarPeso(pl, pesos, "0");
			pl.Mochila.Tirar(pesos);
			return (subiu, treinando);
		}

		try
		{
			// (2026-10-24) 300 PASSES (60 s), e nao 60: o vigor do treino passou a ser proporcional ao peso (dono), e com o peso no teto
			// (8x) o tanque cheio dura uns 118 passes (pelo quadrado eram ~15). O cenario continua o mesmo -- o treino com peso para de
			// cansaco no meio da janela, e a maestria tem de seguir subindo depois.
			const int N = 300;
			var comPeso = Passes(N, treinar: true, comPeso: true);
			var parado = Passes(N, treinar: false, comPeso: false);
			MaestriaSoNoTreinoDeTeste = true;
			(double Subiu, int Treinando) deAntes;
			try { deAntes = Passes(N, treinar: true, comPeso: true); }
			finally { MaestriaSoNoTreinoDeTeste = false; }

			AfirmarPesos("(montagem) com os pesos no maximo numa gravidade 10x, o treino CANSA antes da metade dos passes (o vigor proporcional ao "
					  + "peso: no teto de 8x o tanque dura uns 24 s) -- o cenario do relato", comPeso.Treinando < N / 2,
					  $"treinando em {comPeso.Treinando} de {N} passes");
			AfirmarPesos("**A MAESTRIA DE GRAVIDADE SOBE COM PESO** (*\"usar peso na gravidade aparentemente n ta deixando a gravidade ser "
					  + "masterizada\"*): os 300 passes (60 s) contam todos, com o treino parado de cansaco ou nao -- como no DM (`Gravity.dm:30-33`)",
					  comPeso.Subiu > 0 && deAntes.Subiu > 0 && comPeso.Subiu > deAntes.Subiu * 1.8,
					  $"subiu {comPeso.Subiu:0.#####}; no jogo de antes {deAntes.Subiu:0.#####}");
			AfirmarPesos("...e parado na gravidade tambem: o corpo se acostuma estando nela (o esmagamento e o preco)", parado.Subiu > 0,
					  $"subiu {parado.Subiu:0.#####}");
			AfirmarPesos("(defeito injetado: a maestria so no passe do treino, o jogo de antes) o treino com peso para de cansaco e a maestria para "
					  + "junto -- a regua de cima REPROVA", deAntes.Treinando < N / 2 && deAntes.Subiu < comPeso.Subiu * 0.6,
					  $"treinando {deAntes.Treinando} de {N}; subiu {deAntes.Subiu:0.#####}");

			// ---- (2026-10-29, o pedido 175) O PESO IDEAL DESTA GRAVIDADE: o botao do teclado da %, pelo `AjustarPeso` de producao ----
			(double Razao, double Ganho, double Esmaga, double Pct, List<string> Disse) Ideal(double gravidade, double maestria, double tetoEmLimites)
			{
				f.Planetgrav = gravidade;
				f.gravmult = 0;
				f.GravMastered = maestria;
				f.train = f.med = false;
				f.Tick(agoraMs: NowMs());
				string pesos = PesoDeTreino.IdDe(Math.Max(f.weight_cap_hw, 1) * tetoEmLimites, "");
				pl.Mochila.Guardar(pesos);
				List<string> disse = Ouvir(() => AjustarPeso(pl, pesos, PesoDeTreino.ArgumentoDoIdeal));
				var medido = (f.weight_ratio, f.weight, Jandirus.Core.Stats.Esmagamento.Razao(f), f.pesoPct, disse);
				AjustarPeso(pl, pesos, "0");
				pl.Mochila.Tirar(pesos);
				return medido;
			}
			var naGravidade = Ideal(10, 5, GainKnobs.WeightItemCapMult);   // a gravidade ja esmaga 2x
			var naTerra = Ideal(1, 5, GainKnobs.WeightItemCapMult);        // a gravidade nao esmaga nada
			var leve = Ideal(10, 5, 0.01);                                  // o peso maximo nem chega perto do ideal
			AfirmarPesos("(o pedido 175) **O PESO IDEAL DESTA GRAVIDADE**: a 10x com a maestria em 5 (a gravidade ja esmaga 2x) o botao veste o peso "
					  + "que pesa 2x o limite do corpo -- 4x de ganho, e o esmagamento nao passa do que a gravidade ja faz",
					  Math.Abs(naGravidade.Razao - 2) < 0.1 && Math.Abs(naGravidade.Ganho - 4) < 0.2 && naGravidade.Esmaga < 2.1,
					  $"razao {naGravidade.Razao:0.###}, ganho {naGravidade.Ganho:0.##}x, esmagamento {naGravidade.Esmaga:0.###}, {naGravidade.Pct:0.#}%");
			AfirmarPesos("(o pedido 175) ...e onde a gravidade nao esmaga, o ideal e o limite do corpo: 2x de ganho, sem esmagar",
					  Math.Abs(naTerra.Razao - 1) < 0.05 && naTerra.Esmaga <= 1.05 && Math.Abs(naTerra.Ganho - 2) < 0.1,
					  $"razao {naTerra.Razao:0.###}, ganho {naTerra.Ganho:0.##}x, esmagamento {naTerra.Esmaga:0.###}, {naTerra.Pct:0.#}%");
			AfirmarPesos("(o pedido 175) ...e com o peso maximo leve demais, ele veste 100% e diz pra melhorar o peso",
					  Math.Abs(leve.Pct - 100) < 1e-6 && Disse(leve.Disse, "melhore o peso máximo"), $"{leve.Pct:0.#}% | {Ultimos(leve.Disse)}");
		}
		finally
		{
			f.GravMastered = maestriaGuardada;
			f.Planetgrav = gravGuardada;
			f.gravmult = gmultGuardado;
			f.train = f.med = false;
		}
	}

	// =====================================================================
	// A) O GANHO AUTOMATICO (2026-12-11, o pedido 361)
	// =====================================================================
	/// <summary>
	/// (2026-12-11, o pedido 361) O PESO QUE ACOMPANHA O GANHO ESCOLHIDO -- o dono: *"uma opcao pro peso automaticamente acompanhar o
	/// multiplicador q vc quer [...] (entrar e sair da gravidade o jogo tem q recalcular)"*. Pelas portas de producao: o `item_auto` (o verbo
	/// da mochila), o passe do `Treinar` (a maquina de gravidade, o corpo que cresce), a troca de zona (`AplicarGravidade`), o "ajustar", o
	/// "tirar" e o "equipar", o save, a ficha lenta e o nocaute (`CombatState.Nocautear`, o relogio dele no `CombatState.Tick` e o
	/// `Levantar`). O limite do corpo e escrito num numero redondo acima do natural (o recorde nao desce), e os dois pesos sao feitos pra a
	/// conta dar numeros exatos: `p` chega a 9x no 100% na gravidade 1 (o teto, 8x), e `l` a 5,11x.
	/// </summary>
	private void AOPesoNoMultiplicador(ServerPlayer pl)
	{
		GD.Print("[pesos] -- A) (o pedido 361) o ganho automatico: o peso acompanha o multiplicador escolhido, na gravidade que for --");
		Fighter f = pl.Ficha;
		double gravGuardada = f.Planetgrav, gmultGuardado = f.gravmult, maestriaGuardada = f.GravMastered, limiteGuardado = f.weight_cap_hw;
		double alvoGuardado = f.pesoAlvo, pctGuardada = f.pesoPct;
		string p = "", l = "";

		// a gravidade do chao com a maestria nela (sem esmagar pela gravidade), um passe de ficha de producao (o `Treinar` e o tique, como o
		// `TickFichas`), e um verbo da mochila com o que o servidor disse
		void Gravidade(double g) { f.Planetgrav = g; f.gravmult = 0; f.GravMastered = g; }
		void Passes(int n) { for (int i = 0; i < n; i++) { Treinar(pl); f.Tick(agoraMs: NowMs()); } }
		List<string> Item(string acao, string arg) => Ouvir(() => ComandoDeItem(pl, "item_" + acao, arg));
		static bool Perto(double x, double y) => Math.Abs(x - y) <= Math.Max(Math.Abs(y), 1) * 0.002;

		try
		{
			pl.Combate.LutandoDeVerdade = pl.Combate.EmCombate = pl.Combate.BrigandoComAlguem = 0;
			f.IsInFight = false;
			f.stamina = f.maxstamina;
			f.train = f.med = false;
			Gravidade(1);
			if (f.pesoVestido.Length > 0) AjustarPeso(pl, f.pesoVestido, "0");
			f.pesoAlvo = 0;
			f.pesoPct = 30;
			f.Tick(agoraMs: NowMs());
			double r = Math.Max(Math.Ceiling(2 * f.weight_cap_hw), 20_000);
			f.weight_cap_hw = r;
			f.Tick(agoraMs: NowMs());
			p = PesoDeTreino.IdDe(r * 4.5, "");
			l = PesoDeTreino.IdDe(r * 2.555, "");
			pl.Mochila.Guardar(p);
			pl.Mochila.Guardar(l);
			double mp = PesoDeTreino.MaximoDe(p);
			AfirmarPesos("(o pedido 361) (montagem) dois pesos na mochila (um chega a 9x no 100% na gravidade 1, o outro a 5,11x), nada vestido, o "
						 + "automatico desligado, 30% guardados a mao -- e o limite do corpo num numero redondo que o tique nao desce",
						 pl.Mochila.Quantos(p) == 1 && pl.Mochila.Quantos(l) == 1 && f.Weighted == 0 && f.pesoAlvo == 0 && f.weight_cap_hw == r,
						 $"p '{p}', l '{l}'; vestindo {f.Weighted:N0}; limite {f.weight_cap_hw:N0} (escrito {r:N0})");

			// A1: o verbo da mochila liga, e veste no ganho
			List<string> disse1 = Item(PesoDeTreino.AcaoAuto, p + "/4");
			Passes(3);
			AfirmarPesos("A1. (o pedido 361) **O \"AUTO\" DA MOCHILA LIGA O GANHO E VESTE NELE** (*\"eu posso escolher nas opcoes do peso pra ele se "
						 + "auto ajustar pra 2x ganhos, 3x, 4x... ate 8x\"*): 4x na gravidade 1 veste o dobro do limite do corpo -- e a % guardada a mao fica",
						 f.pesoAlvo == 4 && f.pesoVestido == p && Perto(f.Weighted, 2 * r) && Math.Abs(f.weight - 4) < 0.02 && f.pesoPct == 30
						 && Disse(disse1, PesoDeTreino.FraseDoAutoLigado(4)),
						 $"alvo {f.pesoAlvo}; vestido '{f.pesoVestido}'; {f.Weighted:N0} kg (esperado {2 * r:N0}); ganho {f.weight:0.###}x; "
						 + $"guardada {f.pesoPct:0.#}% | {Ultimos(disse1)}");

			// A2: a maquina de gravidade -- o passe do treino
			double pctAntes = f.pesoPct;
			Gravidade(10);
			Passes(3);
			AfirmarPesos("A2. (o pedido 361) **NA GRAVIDADE 10 O PASSE DO TREINO REFAZ O PESO** (*\"o mesmo pra se eu mudar o nivel de gravidade\"*): "
						 + "um decimo dos kg, o ganho em 4x -- e a % guardada nao muda (so os kg: nada que a mochila redesenhe)",
						 Perto(f.Weighted, 0.2 * r) && Math.Abs(f.weight - 4) < 0.02 && f.pesoPct == pctAntes,
						 $"{f.Weighted:N0} kg (esperado {0.2 * r:N0}); ganho {f.weight:0.###}x; guardada {f.pesoPct:0.#}% (antes {pctAntes:0.#}%)");

			// A3: a troca de zona -- a Terra puxa 1
			AplicarGravidade(pl);
			AfirmarPesos("A3. (o pedido 361) **NA TROCA DE ZONA O PESO VEM JUNTO, NA HORA** (*\"entrar e sair da gravidade o jogo tem q recalcular\"*): da "
						 + "gravidade 10 pra Terra, o `AplicarGravidade` volta o peso aos kg da gravidade 1 antes do tique -- 4x sem esperar passe",
						 f.Planetgrav == 1 && Perto(f.Weighted, 2 * r) && Math.Abs(f.weight - 4) < 0.02,
						 $"chao {f.Planetgrav}; {f.Weighted:N0} kg (esperado {2 * r:N0}); ganho {f.weight:0.###}x");

			// A4: o corpo que cresce alem do que o peso alcanca
			f.weight_cap_hw = 2 * mp / 3;
			Passes(3);
			bool cem = Perto(f.Weighted, mp) && Math.Abs(f.weight - 3) < 0.02 && f.pesoAlvo == 4;
			string detalhe4 = $"{f.Weighted:N0} de {mp:N0} kg; ganho {f.weight:0.###}x; alvo {f.pesoAlvo}";
			f.weight_cap_hw = r;
			Passes(2);
			AfirmarPesos("A4. (o pedido 361) **O CORPO QUE CRESCE ALEM DO PESO O DEIXA NO 100%** (*\"se eu me adaptar ao peso e mesmo em 100% ele n "
						 + "conseguir dar 8x, o peso fica em 100%\"*): com o limite do corpo em 2/3 do maximo, 4x nao cabe -- o peso inteiro, 3x, e o "
						 + "alvo continua 4x", cem, detalhe4);

			// A5: o ganho que o peso nao alcanca e recusado, com o maximo dele
			double kg5 = f.Weighted;
			List<string> disse5 = Item(PesoDeTreino.AcaoAuto, l + "/8");
			AfirmarPesos("A5. (o pedido 361) **O GANHO QUE O PESO NAO ALCANCA E RECUSADO** (*\"se eu por um peso q n tem como chegar nesses ganhos, ele "
						 + "n vai ter essa opcao\"*): 8x num peso que chega a 5,1x -- a recusa diz o maximo, e nada muda",
						 Disse(disse5, PesoDeTreino.FraseDoAlvoAlemDoPeso(51)) && f.pesoAlvo == 4 && f.pesoVestido == p && f.Weighted == kg5,
						 $"alvo {f.pesoAlvo}; vestido '{f.pesoVestido}'; {f.Weighted:N0} kg | {Ultimos(disse5)}");

			// A6: a virgula e o ponto -- e o que arredondaria pra zero sem ser zero nao desliga (os 7,5x ficam)
			Item(PesoDeTreino.AcaoAuto, p + "/7,5");
			double comVirgula = f.pesoAlvo;
			List<string> disse6 = Item(PesoDeTreino.AcaoAuto, p + "/0,04");
			double quaseZero = f.pesoAlvo;
			Item(PesoDeTreino.AcaoAuto, p + "/6");
			Item(PesoDeTreino.AcaoAuto, p + "/7.5");
			double comPonto = f.pesoAlvo;
			AfirmarPesos("A6. (o pedido 361) **UMA CASA, COM VIRGULA OU PONTO** (*\"o jogador pode digitar o valor ate 1 casa decimal nesse multiplicador "
						 + "como 7.5x\"*): \"7,5\" e \"7.5\" ligam os dois 7,5x -- e \"0,04\" (uma casa: zero) e um numero invalido, e nao o desligar",
						 comVirgula == 7.5 && quaseZero == 7.5 && Disse(disse6, "número inválido.") && comPonto == 7.5,
						 $"\"7,5\" -> {comVirgula}; \"0,04\" -> {quaseZero}; \"7.5\" -> {comPonto} | {Ultimos(disse6)}");

			// A7: o ajuste a mao desliga
			Item("ajustar", p + "/40");
			Gravidade(10);
			Passes(3);
			AfirmarPesos("A7. (o pedido 361) **O AJUSTE A MAO DESLIGA O AUTOMATICO**: 40% pelo teclado -- o peso fica nos 40% na gravidade 10, e a % "
						 + "guardada e a escolhida", f.pesoAlvo == 0 && f.pesoPct == 40 && Perto(f.Weighted, 0.4 * mp),
						 $"alvo {f.pesoAlvo}; guardada {f.pesoPct:0.#}%; {f.Weighted:N0} kg (esperado {0.4 * mp:N0})");

			// A8: o teto -- 8x na gravidade 10
			List<string> disse8 = Item(PesoDeTreino.AcaoAuto, p + "/8");
			Passes(3);
			AfirmarPesos("A8. (o pedido 361) **O TETO, 8x, NA GRAVIDADE 10**: quatro decimos do limite do corpo",
						 f.pesoAlvo == 8 && Math.Abs(f.weight - 8) < 0.02 && Perto(f.Weighted, 0.4 * r),
						 $"alvo {f.pesoAlvo}; ganho {f.weight:0.###}x; {f.Weighted:N0} kg (esperado {0.4 * r:N0}) | {Ultimos(disse8)}");

			// A9: o save
			Persistir(pl);
			double? doDisco = _store?.Carregar(pl.Conta)?.Slots[pl.Slot]?.Ficha.pesoAlvo;
			AfirmarPesos("A9. (o pedido 361) **O GANHO ESCOLHIDO VAI PRO SAVE**: o disco tem os 8x", doDisco == 8, $"no disco {doDisco}");

			// A10: tirar nao desliga, e o "equipar" veste no ganho
			Item("tirar", p);
			Passes(2);
			bool tirou = f.Weighted == 0 && f.pesoVestido == "" && f.pesoAlvo == 8;
			string detalhe10 = $"tirado: {f.Weighted:N0} kg, vestido '{f.pesoVestido}', alvo {f.pesoAlvo}";
			Item("equipar", p);
			AfirmarPesos("A10. (o pedido 361) **TIRAR NAO DESLIGA, E O \"EQUIPAR\" VESTE NO GANHO**: tirado, nada no corpo e os 8x guardados (o passe "
						 + "nao veste sozinho); o \"equipar\" veste de novo nos 8x da gravidade 10",
						 tirou && Perto(f.Weighted, 0.4 * r) && f.pesoVestido == p && f.pesoAlvo == 8,
						 $"{detalhe10}; equipado: {f.Weighted:N0} kg (esperado {0.4 * r:N0}), vestido '{f.pesoVestido}', alvo {f.pesoAlvo}");

			// A11: o zero desliga e deixa o peso; a ficha lenta leva o ganho e o maximo, e sai de novo quando ele muda
			if (f.pesoAlvo != 8 || f.pesoVestido != p) Item(PesoDeTreino.AcaoAuto, p + "/8");
			double kg11 = f.Weighted;
			List<Jandirus.Net.Protocol.AtributosState>? escutaGuardada = EscutaDeAtributos;
			List<Jandirus.Net.Protocol.AtributosState> fichas = [];
			EscutaDeAtributos = fichas;
			Jandirus.Net.Protocol.AtributosState ligado, desligado;
			List<string> disse11;
			int saidas;
			try
			{
				pl.SigAtributos = "";
				MandarAtributos(pl);
				ligado = fichas.Count > 0 ? fichas[^1] : default;
				int antes = fichas.Count;
				disse11 = Item(PesoDeTreino.AcaoAuto, p + "/0");
				MandarAtributos(pl);
				saidas = fichas.Count - antes;
				desligado = fichas.Count > 0 ? fichas[^1] : default;
			}
			finally { EscutaDeAtributos = escutaGuardada; }
			Gravidade(1);
			Passes(2);
			AfirmarPesos("A11. (o pedido 361) **O ZERO DESLIGA E DEIXA O PESO COMO ESTA, E A FICHA LENTA DIZ**: ligada, ela leva 8x e o maximo (8x); "
						 + "desligado, ela sai de novo com 0 -- e a gravidade que muda nao mexe mais no peso",
						 f.pesoAlvo == 0 && Disse(disse11, PesoDeTreino.FraseDoAutoDesligado) && ligado.PesoAlvo == 80 && ligado.PesoAlvoMax == 80
						 && saidas == 1 && desligado.PesoAlvo == 0 && f.Weighted == kg11,
						 $"alvo {f.pesoAlvo}; ficha ligada {ligado.PesoAlvo}/{ligado.PesoAlvoMax}, {saidas} saida(s) depois, desligada {desligado.PesoAlvo}; "
						 + $"{f.Weighted:N0} kg (antes {kg11:N0}) | {Ultimos(disse11)}");

			// A12: O DESMAIO DESLIGA O AUTOMATICO (o dono, perguntado: "Sim, desliga") -- uma vez, com uma linha no chat, e o peso fica vestido
			// como esta. No 8x da gravidade 10 o corpo cai pela porta de producao (`Nocautear`) e o funil do desmaio desliga na hora; os passes e a
			// Terra com ele no chao nao mexem nos kg; o relogio de producao do nocaute o levanta, e de pe nada veste de novo; a ficha lenta sai
			// com o zero e nao volta. E o instante: o corpo que cai, religa os 8x no chao e levanta entre dois passes -- nenhum passe o ve caido.
			Gravidade(10);
			List<string> disse12 = Item(PesoDeTreino.AcaoAuto, p + "/8");
			Passes(3);
			double kg12 = f.Weighted;
			bool ligou12 = f.pesoAlvo == 8 && Perto(kg12, 0.4 * r) && Math.Abs(f.weight - 8) < 0.02;
			string frase12 = PesoDeTreino.FraseDoAutoDesligadoPeloDesmaio;
			static int Vezes(List<string> ditas, string frase) => ditas.FindAll(dita => dita == frase).Count;
			List<Jandirus.Net.Protocol.AtributosState>? escutaGuardada12 = EscutaDeAtributos;
			List<Jandirus.Net.Protocol.AtributosState> fichas12 = [];
			EscutaDeAtributos = fichas12;
			List<string> naQueda12, noChao12, deVolta12;
			bool desligou12, ficou12;
			int quadros12 = 0;
			try
			{
				pl.SigAtributos = "";
				MandarAtributos(pl);
				naQueda12 = Ouvir(() => pl.Combate.Nocautear(Jandirus.Core.Combat.MeleeResolver.TetoDoNocaute, porVital: false));
				desligou12 = f.KO && f.pesoAlvo == 0 && Vezes(naQueda12, frase12) == 1 && f.Weighted == kg12;
				noChao12 = Ouvir(() =>
				{
					Passes(2);
					MandarAtributos(pl);
					AplicarGravidade(pl);
					MandarAtributos(pl);
					Passes(2);
					MandarAtributos(pl);
				});
				ficou12 = f.KO && f.pesoAlvo == 0 && f.Planetgrav == 1 && f.Weighted == kg12;
				// quem levanta e o relogio de producao do nocaute: o `CombatState.Tick` de cada quadro (30 Hz) e um passe a cada `TicksPorFicha`
				// quadros, a ordem do `Tick` do servidor -- sem relogio de parede; o teto e o dobro do nocaute (o dobro do desmaio pela cabeca)
				int teto12 = 2 * (int)Math.Ceiling(Jandirus.Core.Combat.MeleeResolver.TetoDoNocaute) * Jandirus.Net.Protocol.TickHz;
				deVolta12 = Ouvir(() =>
				{
					for (int quadro = 1; f.KO && quadro <= teto12; quadro++)
					{
						pl.Combate.Tick(Jandirus.Net.Protocol.TickSeconds);
						if (!f.KO) pl.Combate.SincronizarVida();   // o `TickCombate` sincroniza a vida de quem levantou
						quadros12 = quadro;
						if (quadro % TicksPorFicha == 0) Passes(1);
					}
					Passes(3);
					MandarAtributos(pl);
				});
			}
			finally { EscutaDeAtributos = escutaGuardada12; }
			bool dePe12 = !f.KO && f.pesoAlvo == 0 && f.Weighted == kg12 && Vezes(noChao12, frase12) == 0 && Vezes(deVolta12, frase12) == 0;
			// a ficha lenta: a primeira (forcada antes do desmaio) diz 8x, a ultima diz zero, e o ganho mudou UMA vez no meio
			int viradas12 = 0;
			for (int n12 = 1; n12 < fichas12.Count; n12++) if (fichas12[n12].PesoAlvo != fichas12[n12 - 1].PesoAlvo) viradas12++;
			bool fichasOk12 = fichas12.Count >= 2 && fichas12[0].PesoAlvo == 80 && fichas12[^1].PesoAlvo == 0 && viradas12 == 1;
			string detalhe12 = $"ligou {ligou12}: {kg12:N0} kg (esperado {0.4 * r:N0}); na queda {desligou12} ({Vezes(naQueda12, frase12)} "
							   + $"frase); na Terra caido {ficou12} (chao {f.Planetgrav}); de pe no quadro {quadros12}: {dePe12}, {f.Weighted:N0} kg, alvo "
							   + $"{f.pesoAlvo}; fichas [{string.Join(",", fichas12.ConvertAll(ficha => ficha.PesoAlvo))}] {fichasOk12}";
			// o instante: o limite do corpo volta ao numero redondo (o nocaute o subiu, e o recorde nao desce) e os 8x ligam de novo; o corpo
			// cai (o funil desliga), religa os 8x na mochila ainda no chao (o tique do ajuste roda caido, e e nele que desliga de novo) e levanta
			// antes do proximo passe (o `Levantar` de quem acode na hora): nenhum passe o ve no chao, e de pe nada veste de novo
			f.weight_cap_hw = r;
			Gravidade(10);
			Item(PesoDeTreino.AcaoAuto, p + "/8");
			Passes(3);
			double kgDeNovo12 = f.Weighted;
			bool religou12 = f.pesoAlvo == 8 && Perto(kgDeNovo12, 0.4 * r) && Math.Abs(f.weight - 8) < 0.02;
			List<string> noInstante12 = Ouvir(() =>
			{
				pl.Combate.Nocautear(Jandirus.Core.Combat.MeleeResolver.TetoDoNocaute, porVital: false);
				ComandoDeItem(pl, "item_" + PesoDeTreino.AcaoAuto, p + "/8");
				pl.Combate.Levantar();
				Passes(3);
			});
			bool instante12 = religou12 && !f.KO && f.pesoAlvo == 0 && f.Weighted == kgDeNovo12 && Vezes(noInstante12, frase12) == 2;
			string instanteDito12 = $"religou {religou12}, {f.Weighted:N0} kg (antes {kgDeNovo12:N0}), alvo {f.pesoAlvo}, "
									+ $"{Vezes(noInstante12, frase12)} frase(s)";
			// (2026-12-11, o pedido 361) o peso FORA do corpo -- o dono: qualquer desmaio. O limite de volta ao redondo, os 8x de novo e o peso
			// tirado: o "tirar" nao desliga (a A10), e o automatico fica ligado sem nada no corpo; o desmaio o desliga do mesmo jeito, com uma
			// frase, e o peso segue fora
			f.weight_cap_hw = r;
			Gravidade(10);
			Item(PesoDeTreino.AcaoAuto, p + "/8");
			Passes(3);
			Item("tirar", p);
			bool fora12 = f.pesoAlvo == 8 && f.Weighted == 0;
			List<string> foraDoCorpo12 = Ouvir(() => pl.Combate.Nocautear(Jandirus.Core.Combat.MeleeResolver.TetoDoNocaute, porVital: false));
			bool desligouFora12 = fora12 && f.KO && f.pesoAlvo == 0 && f.Weighted == 0 && Vezes(foraDoCorpo12, frase12) == 1;
			pl.Combate.Levantar();
			AfirmarPesos("A12. (o pedido 361) **O DESMAIO DESLIGA O GANHO AUTOMATICO** (o dono: *\"Sim, desliga\"*): 8x na gravidade 10 e o corpo "
						 + "nocauteado -- o desmaio desliga na hora, com uma frase, e os kg ficam os de antes; os passes, a Terra com ele no chao e o "
						 + "relogio do nocaute ate levantar nao mexem neles, e a ficha lenta sai com o zero e nao volta; e o corpo que cai, religa no "
						 + "chao e levanta entre dois passes fica desligado, com uma frase a cada vez; e com o peso fora do corpo (tirado, "
						 + "o automatico ligado) o desmaio desliga do mesmo jeito, com uma frase",
						 ligou12 && desligou12 && ficou12 && dePe12 && fichasOk12 && instante12 && desligouFora12,
						 $"{detalhe12}; o instante: {instanteDito12}; fora do corpo: tirou {fora12}, desligou {desligouFora12} "
						 + $"({Vezes(foraDoCorpo12, frase12)} frase) | {Ultimos(disse12)} | {Ultimos(noInstante12)}");
		}
		finally
		{
			if (f.KO) pl.Combate.Levantar();
			if (f.pesoVestido.Length > 0) AjustarPeso(pl, f.pesoVestido, "0");
			if (p.Length > 0) pl.Mochila.Tirar(p);
			if (l.Length > 0) pl.Mochila.Tirar(l);
			f.Planetgrav = gravGuardada;
			f.gravmult = gmultGuardado;
			f.GravMastered = maestriaGuardada;
			f.weight_cap_hw = limiteGuardado;
			f.pesoAlvo = alvoGuardado;
			f.pesoPct = pctGuardada;
			f.train = f.med = false;
			f.Tick(agoraMs: NowMs());
		}
	}
}
