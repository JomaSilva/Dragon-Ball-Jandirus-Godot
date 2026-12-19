using Godot;
using Jandirus.Core.Ai;
using Jandirus.Core.Npc;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// BANCADA DO CUI E DAS FORCAS GINYU NA SAGA DO FREEZA (`--ginyuteste`, 2026-11-05, o pedido 230 e a correcao dele). O jogador entra pela porta
/// (e jogador de verdade pro marco) e a bancada anda a saga de Namek inteira pelas portas de producao (o `TickDasSagas`, a virada do dia, a
/// morte do chefe, o tique da IA e o da tropa). O dono: *"dps do vegeta e nappa quando baterem 20k de bp na terra vai acontecer os 7 dias do
/// freeza, so q dps dos 7 dias, cui vai aparecer la junto com o exercito do freeza ... apos a derrota de cui alguns minutos dps ginyu force
/// chega, dps deles passam alguns minutos e freeza aparece (e em todas as etapas os soldados ja estao no planeta)"*:
///
///   A. O DADO: a saga de Namek com o marco de 20 mil contado na Terra, as tres etapas na ordem (o Cui pelos dias; as Forcas Ginyu pela queda
///      dele, de pod, em fila, um de cada vez; o Freeza pela queda do Ginyu), a tropa, e os poderes do dono;
///   B. O MARCO NA TERRA: 19.999 na Terra nao, 50 mil em Namek nao (nem fica anotado), 20 mil na Terra sim -- os 7 dias do Freeza;
///   C. OS 7 DIAS: no sexto ninguem; no setimo o Cui aparece em Namek JUNTO COM O EXERCITO, de folha propria, armadura e 18 mil -- e as
///      Forcas Ginyu e o Freeza NAO chegam pelos dias;
///   D. A QUEDA DO CUI: a fala avisa, a tropa FICA, a chegada se arma (e se arma de novo depois de um reinicio), e no prazo as cinco pods caem
///      UMA AO LADO DA OUTRA; o Guldo luta e os outros quatro so observam, intocaveis;
///   D6-D9. OS CORPOS: as folhas do Guldo, do Burter e do Ginyu; o Jeice vermelho de cabelo branco; o Recoome laranja e maior; a armadura;
///   E. A FILA: quem espera a vez fica ao lado da propria pod;
///   F. UM DE CADA VEZ: Guldo, Recoome, Burter, Jeice, Ginyu;
///   G. O GINYU CAI: a tropa fica, e no prazo o Freeza aparece -- com os soldados ainda no planeta; o Freeza cai, a saga fecha e a tropa vai;
///   H. O BURTER VELOZ: o mesmo corpo anda 1,5 vez mais no mesmo passo;
///   I. OS CARECAS (o pedido 231): a tropa, o Cui, o Guldo, o Burter e o Ginyu sem cabelo em 24 nascimentos cada -- e o Jeice, o Recoome e o
///      povo Alien com o deles.
/// </summary>
public partial class GameServer
{
	private const string ContaDaBancadaGinyu = "bancada_ginyu_ag";

	private bool _ginyuRodando, _ginyuJaRodou;
	private int _ginOk, _ginFalhou;

	private static readonly string[] AsForcasGinyu = ["guldo", "recoome", "burter", "jeice", "ginyu"];

	private void AfirmarGin(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _ginOk++; GD.Print($"[ginyu]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _ginFalhou++; GD.PrintErr($"[ginyu]   FALHA {nome}   [{detalhe}]"); }
	}

	public void RodarBancadaDasForcasGinyu(int porta)
	{
		if (_ginyuRodando || _ginyuJaRodou) return;
		_ginyuRodando = _ginyuJaRodou = true;
		_ginOk = _ginFalhou = 0;
		GD.Print("[ginyu] ================ O CUI E AS FORCAS GINYU NA SAGA DO FREEZA (dono, 2026-11-05, o pedido 230) ================");

		EstadoDasSagas guardado = _sagas;
		long cenaGuardada = UltimaCenaDePodMs;
		int obrasAntes = _noChao.Count;
		var cli = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, cli);
		ServerPlayer? pl = null;
		double bpGuardado = 0;
		double? nascimentoGuardado = null;   // (2026-12-08, o pedido 325) o nascimento do heroi, devolvido no fim
		ZoneKey zonaGuardada = default;
		Vec2 posGuardada = default;
		try
		{
			pl = mesa.EntraNoMundo(cli, ContaDaBancadaGinyu, "Kakarotto");
			AfirmarGin("(montagem) o cliente entra pela porta e e jogador; ha cadeia de sagas, moldes e catalogo de aparencia",
					  pl != null && EhJogador(pl) && _cadeia.Length > 0 && _moldes != null && _visual != null);
			if (pl == null || _moldes == null || _visual == null) return;
			bpGuardado = pl.Ficha.BP;
			// (2026-12-08, o pedido 325) O HEROI CONTA O BP INTEIRO COMO GANHO (o nascimento 0), como antes do pedido: esta bancada poe o BP
			// no marco exato. O marco pelo BP ganho (o nascimento descontado) e medido na M3 da `--chefesteste`. Devolvido no fim.
			nascimentoGuardado = pl.Ficha.bpDeNascimento;
			pl.Ficha.bpDeNascimento = 0;
			zonaGuardada = pl.Zone;
			posGuardada = pl.Pos;

			ODadoDaSagaDeNamek();
			if (OMarcoNaTerraDeNamek(pl) && OCuiChega(pl) is { } cui && ACaidaDoCui(pl, cui) is { } forca)
			{
				OsCorposDaForca(forca);
				AFilaDasPods(pl, forca);
				if (UmDeCadaVez(pl, forca) is { } ginyu) OGinyuCaiEOFreezaAparece(pl, ginyu);
			}
			OBurterVeloz();
			OsCarecas();
		}
		catch (Exception e)
		{
			AfirmarGin("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			CancelarRevanche429();
			DiscoComAsBancadasDeTeste = false;
			EscutaDasSagas = null;
			EscutaDeChegadas = null;
			foreach (ServerPlayer c in ChefesNoMundo()) RemoverNpc(c);
			foreach (int id in _tropa.Keys.ToList())
				if (_players.TryGetValue(id, out ServerPlayer? s)) RemoverNpc(s);
			_tropa.Clear();
			_relogioDaTropa.Clear();
			_observadoresDaSaga.Clear();
			_cenasDePodNaFila.Clear();
			_podsDosChefes.Clear();
			_podDoChefe.Clear();
			_esperaNaFila.Clear();
			_ladoDaFila.Clear();
			UltimaCenaDePodMs = cenaGuardada;
			// AS PODS QUE CAIRAM NA BANCADA SAEM DO CHAO (mobilia do mapa: nao iriam pro disco, mas ficariam em Namek ate o reinicio)
			if (_noChao.Count > obrasAntes)
			{
				var zonas = _noChao.Skip(obrasAntes).Select(o => o.Zona).Distinct().ToList();
				_noChao.RemoveRange(obrasAntes, _noChao.Count - obrasAntes);
				foreach (ZoneKey z in zonas) { AplicarColisaoDasObras(z); MandarObras(z); }
			}
			if (pl != null)
			{
				pl.Ficha.BP = bpGuardado;
				if (nascimentoGuardado is { } nascimentoDoHeroi) pl.Ficha.bpDeNascimento = nascimentoDoHeroi;
				if (!pl.Zone.Equals(zonaGuardada)) MoveToZone(pl.Id, zonaGuardada, posGuardada);
			}
			_sagas = guardado;
			_sagasPorRetomar = false;
			SalvarSagas();
			LimparTudoDaBancada();
			mesa.Fecha();
			if (_store != null)
				try
				{
					string caminho = System.IO.Path.Combine(_store.Pasta, ContaDaBancadaGinyu + ".json");
					if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
				}
				catch { }
			_ginyuRodando = false;
			GD.Print($"[ginyu] ================ {_ginOk} OK, {_ginFalhou} FALHA(S) ================");
		}
	}

	// =====================================================================
	// A. O DADO
	// =====================================================================
	private void ODadoDaSagaDeNamek()
	{
		string ordem = string.Join(" -> ", _cadeia.Select(e => e.Id));
		AfirmarGin("A1. **A SAGA DE NAMEK CONTINUA DEPOIS DO NAPPA E VEGETA, UMA SAGA SO** (*\"Depois do Nappa e Vegeta\"*, e a correcao: o Cui, as Forcas Ginyu "
				  + "e o Freeza na mesma saga), e a cadeia nao tem contradicao",
				  ordem == "freeza_vegeta -> raditz -> saiyajins -> freeza_namek -> cell -> boo" && Sagas.Problemas(_cadeia, _moldes!).Count == 0,
				  $"{ordem}; problemas: {string.Join(" | ", Sagas.Problemas(_cadeia, _moldes!))}");

		EloDaSaga? n = Array.Find(_cadeia, e => e.Id == "freeza_namek");
		AfirmarGin("A2. **O MARCO E DE 20 MIL, CONTADO NA TERRA, E A SAGA E EM NAMEK, COM A TROPA** (*\"quando baterem 20k de bp na terra vai acontecer os 7 "
				  + "dias do freeza\"*)",
				  n is { Planeta: "Namek", GatilhoBp: 20_000, GatilhoNoPlaneta: true, Tropa: not null } && n.OndeContaOMarco == "Earth",
				  n == null ? "sem elo" : $"{n.Planeta}, {n.GatilhoBp:N0} em {n.OndeContaOMarco} ({n.GatilhoNoPlaneta}); tropa {n.Tropa?.Molde}");
		if (n == null) return;

		string chefes = string.Join(", ", n.Chefes.Select(c => c.Molde));
		bool cuiPelosDias = n.Chefes[0] is { Molde: "cui", DiasMin: 7, DiasMax: 7, ChegaDePod: false, ChegaQuandoCair.Length: 0 };
		bool forcaPelaQueda = n.Chefes.Skip(1).Take(5).All(c => c is { ChegaQuandoCair: "cui", ChegaDePod: true, SegundosAposAQueda: >= 60 });
		bool fila = n.Chefes.Skip(2).Take(4).All(c => c.PodAoLadoDe == "guldo") && n.Chefes[1].PodAoLadoDe.Length == 0;
		bool umDeCadaVez = n.Chefes.Length == 7 && n.Chefes[1].ObservaAteCair.Length == 0
						   && Enumerable.Range(2, 4).All(i => n.Chefes[i].ObservaAteCair == n.Chefes[i - 1].Molde);
		bool freezaDepois = n.Chefes[^1] is { Molde: "freeza_namek", ChegaQuandoCair: "ginyu", SegundosAposAQueda: >= 60, ChegaDePod: false };
		AfirmarGin("A3. **AS TRES ETAPAS NA ORDEM**: o Cui pelos 7 dias; as cinco Forcas Ginyu ALGUNS MINUTOS depois da queda dele, de pod, as quatro ao lado da do "
				  + "Guldo, um de cada vez; e o Freeza ALGUNS MINUTOS depois da queda do Ginyu",
				  chefes == "cui, guldo, recoome, burter, jeice, ginyu, freeza_namek" && cuiPelosDias && forcaPelaQueda && fila && umDeCadaVez && freezaDepois,
				  $"{chefes}; Cui {cuiPelosDias}; Forcas pela queda {forcaPelaQueda}; fila {fila}; um de cada vez {umDeCadaVez}; Freeza depois {freezaDepois}");

		(string Molde, double Bp)[] poderes = [("cui", 18_000), ("guldo", 10_000), ("recoome", 40_000), ("jeice", 42_000), ("burter", 43_000), ("ginyu", 120_000)];
		string vistos = string.Join(", ", poderes.Select(p => $"{p.Molde} {_moldes!.Get(p.Molde)?.Estagios.FirstOrDefault()?.Bp:N0}"));
		double vegeta = _moldes!.Get("vegeta_saiyajin")?.Estagios.FirstOrDefault()?.Bp ?? -1;
		double freeza = _moldes.Get("freeza_namek")?.Estagios.FirstOrDefault()?.Bp ?? -1;
		AfirmarGin("A4. **OS PODERES DO DONO**: o Cui com o MESMO poder do Vegeta da saga Saiyajin (*\"ele tem o mesmo poder do vegeta na saga saiyajin\"*), Guldo "
				  + "10 mil, Recoome 40 mil, Jeice 42 mil, Burter 43 mil e o Ginyu 120 mil -- todos chefes de uma ficha so, abaixo do Freeza",
				  poderes.All(p => _moldes.Get(p.Molde) is { Tipo: TipoDeNpc.Chefe, Estagios: [{ } e] } && Math.Abs(e.Bp - p.Bp) < 1 && e.Bp < freeza)
				  && Math.Abs(vegeta - 18_000) < 1,
				  $"{vistos}; Vegeta {vegeta:N0}; Freeza {freeza:N0}");
	}

	// =====================================================================
	// B. O MARCO NA TERRA
	// =====================================================================
	/// <summary>A cadeia do zero, com o Freeza no Vegeta e a saga Saiyajin VENCIDOS (Namek e a vez).</summary>
	private void ZerarGin()
	{
		Zerar();
		foreach (string antes in new[] { "freeza_vegeta", "raditz", "saiyajins" })
		{
			EstadoDoElo e = Elo(antes);
			e.Disparou = true;
			e.Fase = FaseDaSaga.Vencida;
		}
	}

	private bool OMarcoNaTerraDeNamek(ServerPlayer pl)
	{
		ZoneKey terra = ZoneKey.Premade("Earth"), namek = ZoneKey.Premade("Namek");

		ZerarGin();
		MoveToZone(pl.Id, terra, PontoDeNascimento(terra));
		pl.Ficha.BP = 19_999;
		TickDasSagas();
		bool abaixo = !Elo("freeza_namek").Disparou;

		MoveToZone(pl.Id, namek, PontoDeNascimento(namek));
		pl.Ficha.BP = 50_000;
		TickDasSagas();
		bool foraNaoAcorda = !Elo("freeza_namek").Disparou && Elo("freeza_namek").MarcoBatidoPor.Length == 0;
		AfirmarGin("B1. **O MARCO E DE QUEM ESTA NA TERRA**: com 19.999 na Terra a saga nao comeca, e com 50 mil EM NAMEK (o planeta da saga) tambem nao -- nem fica anotado",
				  abaixo && foraNaoAcorda, $"19.999 na Terra: {abaixo}; 50 mil em Namek: {foraNaoAcorda} ('{Elo("freeza_namek").MarcoBatidoPor}')");

		MoveToZone(pl.Id, terra, PontoDeNascimento(terra));
		pl.Ficha.BP = 20_000;
		EscutaDasSagas = [];
		TickDasSagas();
		bool disparou = Elo("freeza_namek") is { Disparou: true, Fase: FaseDaSaga.Contando };
		AfirmarGin("B2. **...E COM 20 MIL NA TERRA COMECAM OS 7 DIAS DO FREEZA** (*\"vai acontecer os 7 dias do freeza\"*): o elo dispara, e o aviso diz os 7 dias",
				  disparou && EscutaDasSagas.Any(t => t.Contains("Ele chegara em 7 dias", StringComparison.Ordinal)),
				  $"namek {Elo("freeza_namek").Fase}; {string.Join(" | ", EscutaDasSagas)}");
		pl.Ficha.BP = 500_000;   // o jogador aguenta a saga daqui pra frente (o marco ja bateu)
		// (2026-12-18, o pedido 429) O pouso exige o desembarque. Nem mesmo um save antigo antecipa a obra.
		AfirmarGin("M429.1. Sem nave do Freeza no aviso dos sete dias",
			!Elo(Namek429).TemNave && NaveDaSagaDeTeste(Namek429) == null);
		return disparou;
	}

	// =====================================================================
	// C. OS 7 DIAS: O CUI E O EXERCITO
	// =====================================================================
	private ServerPlayer? OCuiChega(ServerPlayer pl)
	{
		EstadoDoElo n = Elo("freeza_namek");
		for (int d = 0; d < 6; d++) AvancarUmDia();
		bool noSexto = n.Chefes.TrueForAll(c => c.Fase == FaseDoChefe.ACaminho);
		bool semNave = NaveDaSagaDeTeste(Namek429) == null;
		// O save de antes trazia lugar marcado desde o aviso dos sete dias.
		EloDaSaga elo429 = Array.Find(_cadeia, e => e.Id == Namek429)!;
		bool marcado = SortearOLugarDaNave(elo429, n);
		ReiniciarBab();
		TickDasSagas();
		n = Elo(Namek429);
		AfirmarGin("M429.10. Sem nave no sexto dia, mesmo ao retomar um save antigo com o pouso marcado",
			semNave && marcado && n.Fase == FaseDaSaga.Contando && n.Chefes.Find(c => c.Molde == "cui") is { DiasRestantes: 1 }
			&& NaveDaSagaDeTeste(Namek429) == null);
		EscutaDasSagas = [];
		AvancarUmDia();
		TickDasSagas();   // o tique da tropa: o desembarque
		EstadoDoChefe? ec = n.Chefes.Find(c => c.Molde == "cui");
		ServerPlayer? cui = ec == null ? null : Corpo(ec);
		int soldados = SoldadosDoElo("freeza_namek").Count;
		int juntos = Array.Find(_cadeia, e => e.Id == "freeza_namek")?.Tropa?.ChegamJuntos ?? 0;
		AfirmarGin("C1. **PASSADOS OS 7 DIAS, O CUI APARECE EM NAMEK JUNTO COM O EXERCITO DO FREEZA** (*\"dps dos 7 dias, cui vai aparecer la junto com o exercito do "
				  + "freeza\"*): no sexto dia ninguem; no setimo o Cui esta em Namek, e a tropa desembarcou com ele",
				  noSexto && cui != null && cui.Zone.Equals(ZoneKey.Premade("Namek")) && juntos > 0 && soldados >= juntos
				  && EscutaDasSagas.Any(t => t.Contains("desembarca com o exército", StringComparison.Ordinal)),
				  $"sexto dia: {noSexto}; {string.Join(" | ", n.Chefes.Select(c => $"{c.Molde} {c.Fase}"))}; soldados {soldados} (juntos {juntos}); "
				  + string.Join(" | ", EscutaDasSagas));
		AfirmarGin("M429.11. A nave aparece em Namek junto com Cui e os soldados no setimo dia",
			cui != null && soldados > 0 &&
			NaveDaSagaDeTeste(Namek429) is { } nave && double.IsPositiveInfinity(nave.Armadura)
			&& _obras?.Get(nave.Tipo) is { Arte: "res://Assets/Sprites/Saga429/nave-freeza.tres", PixelX: -112, Densa: true }
			&& ResourceLoader.Exists("res://Assets/Sprites/Saga429/nave-freeza.tres"));
		if (cui == null) return null;

		AfirmarGin("C2. **E O CUI DO DONO**: a folha `Race Kui` num indice reservado, a armadura dos soldados do Freeza (*\"todos eles usam a armadura dos "
				  + "soldados de freeza\"*) e os 18 mil -- e o golpe letal de todo chefe de saga",
				  cui.Visual.Corpo == CapangasDoFreeza.IndiceReservado("Cui") && FolhaDoServidor(cui) == CapangasDoFreeza.Folhas[0]
				  && DeArmaduraDoExercito(cui) && Math.Abs(cui.Ficha.BP - 18_000) < 1 && cui.Combate.Letal,
				  $"corpo {cui.Visual.Corpo} ({FolhaDoServidor(cui)}); roupa {RoupaDe(cui)}; BP {cui.Ficha.BP:N0}");

		for (int d = 0; d < 10; d++) AvancarUmDia();
		AfirmarGin("C3. **AS FORCAS GINYU E O FREEZA NAO CHEGAM PELOS DIAS**: dez dias depois do Cui, os seis continuam a caminho (eles esperam as quedas)",
				  AsForcasGinyu.Append("freeza_namek").All(m => n.Chefes.Find(c => c.Molde == m) is { Fase: FaseDoChefe.ACaminho }),
				  string.Join(" | ", n.Chefes.Select(c => $"{c.Molde} {c.Fase}")));
		return cui;
	}

	/// <summary>A folha do corpo deste NPC, como o catalogo a resolve (o mesmo `CorpoSprite` dos dois lados do fio).</summary>
	private string FolhaDoServidor(ServerPlayer c) => _visual?.CorpoSprite(c.Visual, c.Race, c.Genero) ?? "";

	/// <summary>Este corpo veste a armadura do exercito do Freeza (`Armor 8`, a da tropa)?</summary>
	private static bool DeArmaduraDoExercito(ServerPlayer c) => c.Visual.Roupa.Exists(p => p.Caminho.Contains("Armor 8", StringComparison.Ordinal));

	private static string RoupaDe(ServerPlayer c) => string.Join(",", c.Visual.Roupa.Select(p => System.IO.Path.GetFileNameWithoutExtension(p.Caminho)));

	// =====================================================================
	// D. A QUEDA DO CUI E AS CINCO PODS
	// =====================================================================
	private Dictionary<string, ServerPlayer>? ACaidaDoCui(ServerPlayer pl, ServerPlayer cui)
	{
		const int T = ZoneCollision.TileSize;
		EstadoDoElo n = Elo("freeza_namek");
		EscutaDasSagas = [];
		DerrubarSy(cui, pl);
		TickDasSagas();
		bool armou = AsForcasGinyu.All(m => n.Chefes.Find(c => c.Molde == m) is { Fase: FaseDoChefe.ACaminho, ChegadaArmada: true });
		int soldados = SoldadosDoElo("freeza_namek").Count;
		AfirmarGin("D1. **O CUI CAI E O JOGO AVISA**: a fala dele no chat, e a chegada das cinco armada pra ALGUNS MINUTOS depois -- e a tropa FICA no planeta "
				  + "(*\"em todas as etapas os soldados ja estao no planeta\"*)",
				  armou && soldados > 0 && EscutaDasSagas.Any(t => t.Contains("FORÇAS ESPECIAIS GINYU estão chegando em Namek", StringComparison.Ordinal))
				  && !EscutaDasSagas.Any(t => t.Contains("fogem de Namek", StringComparison.Ordinal)),
				  $"armada {armou}; soldados {soldados}; {string.Join(" | ", n.Chefes.Select(c => $"{c.Molde} {c.Fase}"))}; {string.Join(" | ", EscutaDasSagas)}");

		// O REINICIO: a chegada armada nao vai pro disco (o relogio do mundo recomeca no boot), e o tique a arma de novo -- sem trazer ninguem antes do prazo
		foreach (EstadoDoChefe ec in n.Chefes) { ec.ChegaEm = 0; ec.ChegadaArmada = false; }
		TickDasSagas();
		TickDasSagas();
		bool rearmou = AsForcasGinyu.All(m => n.Chefes.Find(c => c.Molde == m) is { Fase: FaseDoChefe.ACaminho, ChegadaArmada: true } ec && ec.ChegaEm > _relogioDoMundo);
		AfirmarGin("D2. **DEPOIS DE UM REINICIO A CHEGADA SE ARMA DE NOVO**: sem a hora gravada, o tique arma o prazo outra vez -- e dois tiques depois ainda ninguem chegou",
				  rearmou, string.Join(" | ", n.Chefes.Select(c => $"{c.Molde} {c.Fase} {c.ChegaEm - _relogioDoMundo:0}s")));

		int podsAntes = PodsDeChefeDeTeste;
		EscutaDasSagas = [];
		ApressarAsChegadasPelaQuedaDeTeste();
		TickDasSagas();
		var forca = new Dictionary<string, ServerPlayer>();
		foreach (string m in AsForcasGinyu)
			if (n.Chefes.Find(c => c.Molde == m) is { Fase: FaseDoChefe.NoMundo } ec && Corpo(ec) is { } corpo) forca[m] = corpo;
		ZoneKey namek = ZoneKey.Premade("Namek");
		List<Obra> pods = [.. _noChao.Skip(Math.Max(0, _noChao.Count - 5)).Where(o => o.Tipo == "Spacepod" && o.DoMapa && o.Zona.Equals(namek)).OrderBy(o => o.X)];
		bool cinco = forca.Count == 5 && forca.Values.All(c => c.Zone.Equals(namek)) && PodsDeChefeDeTeste == podsAntes + 5 && pods.Count == 5;
		AfirmarGin("D3. **NO PRAZO AS CINCO POUSAM EM NAMEK**, cada uma na sua pod -- e o chat conta as cinco pods",
				  cinco && EscutaDasSagas.Any(t => t.Contains("Cinco space pods caem em Namek", StringComparison.Ordinal)),
				  $"{forca.Count} corpos; pods {PodsDeChefeDeTeste - podsAntes}; {string.Join(" | ", EscutaDasSagas)}");
		if (forca.Count < 5) return null;

		// UMA AO LADO DA OUTRA: as cinco numa fila (leste-oeste), de 2,5 a 6 tiles entre uma e a seguinte (o passo e de 3), todas na mesma faixa de 2 tiles
		List<float> passos = [.. pods.Zip(pods.Skip(1), (a, b) => (b.X - a.X) / T)];
		float faixa = pods.Count == 0 ? 99 : (pods.Max(o => o.Y) - pods.Min(o => o.Y)) / T;
		bool naFila = pods.Count == 5 && passos.All(p => p is >= 2.5f and <= 6) && faixa <= 2;
		bool cadaUmNaSua = forca.Values.All(c => pods.Min(o => (c.Pos - new Vec2(o.X, o.Y)).Length) <= 2 * T);
		AfirmarGin("D4. **AS CINCO PODS UMA AO LADO DA OUTRA** (*\"as 5 space pods vao pousar uma do lado da outra\"*): numa fila, de 2,5 a 6 tiles entre uma e a "
				  + "seguinte, e cada um a dois tiles da sua",
				  naFila && cadaUmNaSua,
				  $"passos {string.Join(", ", passos.Select(p => p.ToString("0.#")))} tiles; faixa {faixa:0.#} tiles; cada um na sua {cadaUmNaSua}");

		bool soOGuldoLuta = !ObservandoDeTeste(forca["guldo"].Id) && !forca["guldo"].Combate.NaoSeFere
							&& AsForcasGinyu.Skip(1).All(m => ObservandoDeTeste(forca[m].Id) && forca[m].Combate.NaoSeFere);
		AfirmarGin("D5. **UM DE CADA VEZ: SO O GULDO LUTA** -- os outros quatro so observam, e nao se ferem enquanto esperam",
				  soOGuldoLuta, string.Join(" | ", AsForcasGinyu.Select(m => $"{m} observa {ObservandoDeTeste(forca[m].Id)} intocavel {forca[m].Combate.NaoSeFere}")));
		return forca;
	}

	// =====================================================================
	// D6-D9. OS CORPOS
	// =====================================================================
	private void OsCorposDaForca(Dictionary<string, ServerPlayer> forca)
	{
		bool folhas = forca["guldo"].Visual.Corpo == CapangasDoFreeza.IndiceReservado("Guldo")
					  && forca["burter"].Visual.Corpo == CapangasDoFreeza.IndiceReservado("Burter")
					  && forca["ginyu"].Visual.Corpo == CapangasDoFreeza.IndiceReservado("Ginyu")
					  && FolhaDoServidor(forca["guldo"]) == CapangasDoFreeza.Folhas[3]
					  && FolhaDoServidor(forca["burter"]) == CapangasDoFreeza.Folhas[2]
					  && FolhaDoServidor(forca["ginyu"]) == CapangasDoFreeza.Folhas[1];
		AfirmarGin("D6. **O GULDO, O BURTER E O GINYU DE FOLHA PROPRIA** (as do dono: `Alien, Guldo`, `Alien, Burter`, `Race Ginyu`)",
				  folhas, string.Join(" | ", new[] { "guldo", "burter", "ginyu" }.Select(m => $"{m} {forca[m].Visual.Corpo} {System.IO.Path.GetFileName(FolhaDoServidor(forca[m]))}")));

		ServerPlayer j = forca["jeice"];
		AfirmarGin("D7. **O JEICE**: corpo de humano (`NewPaleMale`) de PELE VERMELHA, e o cabelo `Kylin` (a `HairKylin1`) pintado de branco (*\"usa o body de um "
				  + "humano mas com pele vermelha e esse cabelo [...] pintado de branco\"*)",
				  CorpoDesenhado(j) == "NewPaleMale" && j.Visual.CorPele is { R: 215, G: 45, B: 45 } && j.Visual.Cabelo == "Kylin"
				  && j.Visual.CorCabelo is { R: >= 240, G: >= 240, B: >= 240 } && _visual!.PeleEmMatiz(j.Visual, j.Race) != null,
				  $"corpo {CorpoDesenhado(j)}; pele {j.Visual.CorPele}; cabelo {j.Visual.Cabelo} {j.Visual.CorCabelo}");

		ServerPlayer r = forca["recoome"];
		AfirmarGin("D8. **O RECOOME**: corpo de humano de pele clara normal, o cabelo do Kid Gohan bem laranja quase vermelho, e 20% maior (*\"escala de "
				  + "tamanho 20% maior q uma pessoa normal\"*)",
				  CorpoDesenhado(r) == "NewPaleMale" && r.Visual.CorPele == null && r.Visual.Cabelo == "Kid Gohan"
				  && r.Visual.CorCabelo is { R: >= 240, G: < 120, B: < 60 } && r.Papel?.Molde.Corpulento == true && LookComCorpoMaior(r) && !LookComCorpoMaior(j),
				  $"corpo {CorpoDesenhado(r)}; pele {r.Visual.CorPele}; cabelo {r.Visual.Cabelo} {r.Visual.CorCabelo}; bit 3: Recoome {LookComCorpoMaior(r)}, Jeice {LookComCorpoMaior(j)}");

		AfirmarGin("D9. **OS CINCO DE ARMADURA DOS SOLDADOS DO FREEZA** (*\"todos eles usam a armadura dos soldados de freeza\"*)",
				  forca.Values.All(DeArmaduraDoExercito), string.Join(" | ", forca.Select(kv => $"{kv.Key} {RoupaDe(kv.Value)}")));
	}

	/// <summary>
	/// O PACOTE DE APARENCIA LIDO COMO O CLIENTE O LE (`GameClient`, no `case S2C.PeerLook`): o bit 3 do segundo byte de marcas e o corpo 20% maior.
	/// </summary>
	private bool LookComCorpoMaior(ServerPlayer p)
	{
		var fio = new NetDataReader(PacoteDeAparencia(p).CopyData());
		fio.GetByte();
		fio.GetInt();
		fio.GetString(Protocol.MaxNomeNoFio);
		fio.GetString(24);
		fio.GetString(8);
		fio.GetAppearance();
		fio.GetByte(); fio.GetByte(); fio.GetString(120);
		return (fio.GetByte() & 8) != 0;
	}

	// =====================================================================
	// E. A FILA
	// =====================================================================
	private void AFilaDasPods(ServerPlayer pl, Dictionary<string, ServerPlayer> forca)
	{
		const int T = ZoneCollision.TileSize;
		ServerPlayer guldo = forca["guldo"], recoome = forca["recoome"], burter = forca["burter"];
		Vec2 ondeChegou = burter.Pos, ondeEstavaORecoome = recoome.Pos;
		// O JOGADOR EM NAMEK, quatro tiles ao sul do Guldo: a IA so pensa em zona com gente (`_zonasComGente`), e na r2 ele ainda estava na Terra
		MoveToZone(pl.Id, guldo.Zone, MapaDaZonaOuCatalogo(guldo.Zone)?.PontoLivrePerto(guldo.Pos + new Vec2(0, 4 * T)) ?? guldo.Pos + new Vec2(0, 4 * T));
		guldo.Moving = false;
		// O RECOOME, DE QUEM O BURTER ESPERA A VEZ, LEVADO DOZE TILES PRO SUL. O chefe sai um tile abaixo da pod (`AoLadoDaPod`) e a pod e obra
		// solida: na r4, com o Recoome no lugar, quem so observasse o parceiro (o passo do Vegeta, `FicarOlhando`) ia olha-lo do lado oposto ao
		// jogador -- ao norte -- e batia na propria pod, parado justo no ponto da espera, e a regua nao separava um passo do outro. Com o Recoome
		// ao sul, esse passo leva o Burter pra longe da pod; o da fila o traz de volta pro lado dela.
		Vec2 longeDaFila = ondeChegou + new Vec2(0, 12 * T);
		recoome.Pos = MapaDaZonaOuCatalogo(recoome.Zone)?.PontoLivrePerto(longeDaFila) ?? longeDaFila;
		recoome.Moving = false;
		float recoomeLonge = (recoome.Pos - ondeChegou).Length;
		burter.Pos = ondeChegou + new Vec2(0, 2 * T);   // tirado do lugar, pro lado do Recoome: ele volta pro lado da pod
		float maisLonge = 0;
		for (int i = 0; i < 60; i++)
		{
			_zonasComGente.Add(pl.Zone.Hash);
			TicarUmCorpo(burter, 0.1, 0.1);
			if (i >= 30) maisLonge = MathF.Max(maisLonge, (burter.Pos - ondeChegou).Length);
		}
		float noFim = (burter.Pos - ondeChegou).Length;
		recoome.Pos = ondeEstavaORecoome;   // o Recoome de volta pra fila (a F1 o derruba de la)
		AfirmarGin("E1. **QUEM ESPERA A VEZ FICA AO LADO DA PROPRIA POD**: o Burter, tirado do lugar, volta pro ponto ao lado da pod dele e fica la (olhando a "
				  + "luta) -- mesmo com o Recoome, de quem ele espera a vez, levado pra longe: nao vai atras do parceiro (como o Vegeta ia atras do Nappa), "
				  + "do Guldo nem do jogador",
				  recoomeLonge >= 8f * T && maisLonge <= 1.2f * T && ObservandoDeTeste(burter.Id),
				  $"o mais longe do ponto, nos ultimos 3 s: {maisLonge / T:0.##} tiles; no fim {noFim / T:0.##}; o Recoome levado a {recoomeLonge / T:0.#} tiles");
	}

	// =====================================================================
	// F. UM DE CADA VEZ
	// =====================================================================
	private ServerPlayer? UmDeCadaVez(ServerPlayer pl, Dictionary<string, ServerPlayer> forca)
	{
		(string Cai, string Entra, string Fala)[] vez =
		[
			("guldo", "recoome", "vez do grande Recoome"),
			("recoome", "burter", "mais rápido do que eu"),
			("burter", "jeice", "Vocês vão pagar por isso"),
			("jeice", "ginyu", "Capitão Ginyu luta pessoalmente"),
		];
		var vistos = new List<string>();
		bool todos = true;
		for (int i = 0; i < vez.Length; i++)
		{
			EscutaDasSagas = [];
			DerrubarSy(forca[vez[i].Cai], pl);
			ServerPlayer entra = forca[vez[i].Entra];
			bool entrou = !ObservandoDeTeste(entra.Id) && !entra.Combate.NaoSeFere
						  && EscutaDasSagas.Any(t => t.Contains(vez[i].Fala, StringComparison.Ordinal));
			bool osOutrosEsperam = AsForcasGinyu.Skip(i + 2).All(m => ObservandoDeTeste(forca[m].Id));
			todos &= entrou && osOutrosEsperam;
			vistos.Add($"{vez[i].Cai} caiu: {vez[i].Entra} entrou {entrou}, os de depois esperam {osOutrosEsperam}");
		}
		AfirmarGin("F1. **CADA QUEDA POE O SEGUINTE NA LUTA, COM A FALA DELE** (*\"Um de cada vez\"*): Guldo, Recoome, Burter, Jeice -- e por ultimo o Ginyu, com "
				  + "os de depois ainda esperando",
				  todos, string.Join(" | ", vistos));
		return forca["ginyu"];
	}

	// =====================================================================
	// G. O GINYU CAI, E O FREEZA APARECE
	// =====================================================================
	private void OGinyuCaiEOFreezaAparece(ServerPlayer pl, ServerPlayer ginyu)
	{
		EstadoDoElo n = Elo("freeza_namek");
		EscutaDasSagas = [];
		DerrubarSy(ginyu, pl);
		TickDasSagas();
		EstadoDoChefe? ecF = n.Chefes.Find(c => c.Molde == "freeza_namek");
		int soldados = SoldadosDoElo("freeza_namek").Count;
		AfirmarGin("G1. **O GINYU CAI: A TROPA FICA, E O FREEZA VEM ALGUNS MINUTOS DEPOIS** (*\"dps deles passam alguns minutos e freeza aparece\"*): a chegada dele "
				  + "armada, ele ainda fora do mundo, e os soldados no planeta",
				  ecF is { Fase: FaseDoChefe.ACaminho, ChegadaArmada: true } && ecF.ChegaEm > _relogioDoMundo && soldados > 0 && n.Fase == FaseDaSaga.EmCurso
				  && EscutaDasSagas.Any(t => t.Contains("O CAPITÃO GINYU FOI DERROTADO", StringComparison.Ordinal))
				  && !EscutaDasSagas.Any(t => t.Contains("fogem de Namek", StringComparison.Ordinal)),
				  $"Freeza {ecF?.Fase} em {ecF?.ChegaEm - _relogioDoMundo:0}s; soldados {soldados}; saga {n.Fase}; {string.Join(" | ", EscutaDasSagas)}");

		EscutaDasSagas = [];
		ApressarAsChegadasPelaQuedaDeTeste();
		TickDasSagas();
		ServerPlayer? freeza = ecF == null ? null : Corpo(ecF);
		soldados = SoldadosDoElo("freeza_namek").Count;
		AfirmarGin("G2. **NO PRAZO O FREEZA APARECE EM NAMEK, COM OS SOLDADOS AINDA LA** (*\"e em todas as etapas os soldados ja estao no planeta\"*)",
				  freeza != null && freeza.Zone.Equals(ZoneKey.Premade("Namek")) && soldados > 0
				  && EscutaDasSagas.Any(t => t.Contains("Freeza chegou a Namek", StringComparison.Ordinal)),
				  $"Freeza {(freeza == null ? "fora" : freeza.Zone.ToString())}; soldados {soldados}; {string.Join(" | ", EscutaDasSagas)}");
		if (freeza == null) return;

		// O FREEZA DE CINCO FORMAS SO CAI DE VEZ NA ULTIMA: nas outras o golpe letal vira a transformacao (`NegarMorteDoChefe`). A bancada o poe na
		// ultima pela porta de sempre (`EntrarNoDegrau`) e o derruba.
		freeza.Papel!.Estagio = freeza.Papel.Molde.Estagios.Length - 1;
		EntrarNoDegrau(freeza, cura: 0, anunciar: false);
		EscutaDasSagas = [];
		DerrubarSy(freeza, pl);
		TickDasSagas();
		TickDasSagas();
		AfirmarGin("G3. **O FREEZA CAI: A SAGA FECHA, E SO AGORA A TROPA VAI EMBORA**",
				  n.Fase == FaseDaSaga.Vencida && SoldadosDoElo("freeza_namek").Count == 0
				  && EscutaDasSagas.Any(t => t.Contains("FREEZA FOI DERROTADO EM NAMEK", StringComparison.Ordinal)),
				  $"saga {n.Fase}; soldados {SoldadosDoElo("freeza_namek").Count}; {string.Join(" | ", EscutaDasSagas)}");
		ProvarRevanche429(pl, freeza.Ficha.BP);
	}

	// (2026-12-18, o pedido 429) O ultimo degrau da luta real alimenta a revanche. Os reinicios passam pelo save de sagas.
	private void ProvarRevanche429(ServerPlayer pl, double pleno)
	{
		bool marcada = _sagas.Revanche429 is { Fase: FaseDaSaga.Contando, Chefes.Count: 2 } espera
			&& espera.Chefes.TrueForAll(c => c.DiasRestantes == 5 && c.Fase == FaseDoChefe.ACaminho)
			&& NaveDaSagaDeTeste(Namek429) == null && !Array.Exists(_cadeia, e => e.Id == Extra429);
		AfirmarGin("M429.2. Freeza de Namek vencido, sem nave e com cinco dias de espera fora da cadeia", marcada);
		if (!marcada) return;
		EscutaDasSagas = [];
		EscutaDeChegadas = [];
		VirouODia(soAsChegadasDeHoje: true);
		for (int i = 0; i < 4; i++) AvancarUmDia();
		bool antes = _sagas.Revanche429 is { } pendente && pendente.Chefes.TrueForAll(c => c.DiasRestantes == 1 && c.Corpo == 0)
			&& NaveDoEloNoMundo(_visita429) == null;
		ReiniciarBab();
		TickDasSagas();
		AfirmarGin("M429.3. Nem recontar o mesmo dia nem reiniciar adianta a dupla",
			antes && NaveDoEloNoMundo(_visita429) == null
			&& _sagas.Revanche429 is { } carregada && carregada.Chefes.TrueForAll(c => c.DiasRestantes == 1 && c.Corpo == 0));
		AvancarUmDia();
		TickDasSagas();
		var visita = _sagas.Revanche429;
		var terra = ZoneKey.Premade("Earth");
		var nave = NaveDoEloNoMundo(_visita429);
		ServerPlayer? mecha = visita == null ? null : Corpo(visita.Chefes[0]);
		ServerPlayer? cold = visita == null ? null : Corpo(visita.Chefes[1]);
		bool luta = nave != null && nave.Zona.Equals(terra) && mecha != null && cold != null && mecha.Id != cold.Id
			&& visita?.Fase == FaseDaSaga.EmCurso && _noChao.Count(o => o.Tipo == NaveDaSaga.TipoDaObra(Extra429)) == 1;
		AfirmarGin("M429.4. No quinto dia dois chefes e uma nave, sem aviso nem cena de chegada",
			luta && EscutaDasSagas.Count == 0 && EscutaDeChegadas.Count == 0 && _cenasDePodNaFila.Count == 0, string.Join(" | ", EscutaDasSagas));
		if (nave == null || mecha == null || cold == null) return;

		var pouso = new Vec2(nave.X, nave.Y);
		bool Ativo(ServerPlayer c) =>
			c.Zone.Equals(terra) && (c.Pos - pouso).Length <= 5 * ZoneCollision.TileSize && c.Papel is { DaSaga: true, Proximo: null }
			&& c.Cerebro != null && c.Combate.Letal && !c.Combate.NaoSeFere && !ObservandoDeTeste(c.Id) && CacaOPlaneta(c) && NivelDeVoo(c) > 0;
		AfirmarGin("M429.5. Os dois lutam desde o pouso e voam, sem aguardar o parceiro", Ativo(mecha) && Ativo(cold));
		AfirmarGin("M429.6. BP do Full Power e 95% dele, cada um na sua unica forma",
			pleno > 0 && Math.Abs(mecha.Ficha.BP - pleno) < 1 && Math.Abs(cold.Ficha.BP - pleno * .95) < 1
			&& FolhaDoServidor(mecha).EndsWith("/Changling - Mecha.tres", StringComparison.Ordinal)
			&& FolhaDoServidor(cold).EndsWith("/Changling - Form 2.tres", StringComparison.Ordinal),
			$"Freeza {pleno:N0}, Mecha {mecha.Ficha.BP:N0} e Cold {cold.Ficha.BP:N0}");
		DerrubarSy(mecha, pl);
		EscutaDasSagas = [];
		ReiniciarBab();
		TickDasSagas();
		TickDasSagas();
		var salvo = _sagas.Revanche429;
		ServerPlayer? voltou = salvo == null ? null : Corpo(salvo.Chefes[1]);
		AfirmarGin("M429.7. Depois da queda de Mecha so King Cold volta, em silencio e no mesmo pouso",
			voltou != null && voltou.Id != cold.Id && voltou.Papel?.Molde.Id == Cold429 && Math.Abs(voltou.Ficha.BP - pleno * .95) < 1
			&& salvo!.Chefes[0] is { Corpo: 0, Fase: FaseDoChefe.Derrotado } && NaveDoEloNoMundo(_visita429) is { } outra
			&& (pouso - new Vec2(outra.X, outra.Y)).Length < .5f && EscutaDasSagas.Count == 0 && EscutaDeChegadas.Count == 0);
		if (voltou == null) return;
		DerrubarSy(voltou, pl);
		AvancarUmDia();
		AfirmarGin("M429.8. A ultima derrota retira a nave e nao arma outra visita",
			_sagas.Revanche429 == null && NaveDoEloNoMundo(_visita429) == null && Elo(Namek429).Fase == FaseDaSaga.Vencida);
		MarcarRevanche429(Elo(Namek429));
		AdminPularSaga(pl, Namek429);
		AfirmarGin("M429.9. Pular Namek administrativamente cancela a visita", _sagas.Revanche429 == null);
	}

	// =====================================================================
	// H. O BURTER VELOZ
	// =====================================================================
	private void OBurterVeloz()
	{
		const float T = ZoneCollision.TileSize;
		Vec2 chao = TerraFirmeG12(16);
		ServerPlayer? burter = NascerNpc("burter", ZonaDaBancadaDeProjetil, chao, 9_230);
		if (burter?.Papel == null) { AfirmarGin("(montagem) o Burter nasce pela porta dos NPCs", false); return; }
		try
		{
			burter.Cerebro = null;
			// VOANDO ALTO, POR CIMA DO CENARIO: a pe o corredor so e de terra firme com o mapa da bancada de projeteis carregado (o
			// `TerraFirmeG12`), e sem ele o veloz parava na agua a 3,5 tiles e a razao saia 1,05 (a r1). Por cima, nada o barra.
			float Andar()
			{
				burter.Pos = chao;
				burter.Voando = true;
				burter.Altitude = Voo.AlturaMaxima;
				for (int i = 0; i < 10; i++) AplicarComando(burter, new Comando { Rumo = new Vec2(1, 0), Olhar = new Vec2(1, 0) }, 0.1);
				return (burter.Pos - chao).Length;
			}
			float veloz = Andar();
			double guardada = burter.Papel.Molde.Velocidade;
			float normal;
			try { burter.Papel.Molde.Velocidade = 1; normal = Andar(); }
			finally { burter.Papel.Molde.Velocidade = guardada; }
			float razao = normal > 0 ? veloz / normal : 0;
			AfirmarGin("H1. **O BURTER VELOZ** (*\"burter (veloz)\"*): o mesmo corpo, no mesmo passo de um segundo, anda 1,5 vez o que andaria na velocidade de sempre",
					  razao is >= 1.4f and <= 1.6f && normal > T,
					  $"veloz {veloz / T:0.##} tiles; de sempre {normal / T:0.##} tiles; razao {razao:0.##}");
		}
		finally { RemoverNpc(burter); }
	}

	// =====================================================================
	// I. OS CARECAS (o pedido 231)
	// =====================================================================
	/// <summary>
	/// (2026-11-05, o pedido 231) O dono: *"Os soldados do freeza, cui, guldo e ginyu n deveriam ter cabelo"* -- e o Burter junto, perguntado
	/// (*"Sim, o Burter tambem"*). As folhas deles ja trazem a cabeca desenhada, e a raca `Alien` sorteava um penteado por cima; o molde de cada
	/// um crava o `Bald` (o caminho do Nappa). Cada molde nasce pela porta dos NPCs (`NascerNpc`, a do chefe e a da tropa) em 24 lugares: o
	/// penteado sai do sorteio pela semente do lugar, e um nascimento so cairia no `Bald` por sorte uma vez em 59. O contra-exemplo: o Jeice e o
	/// Recoome continuam com o cabelo do pedido 230, e o povo Alien continua sorteando o dele -- o careca e do molde, e nao da raca.
	/// </summary>
	private void OsCarecas()
	{
		const int Lugares = 24;
		Vec2 chao = TerraFirmeG12(16);

		// o penteado de cada nascimento, com um "*" quando o cliente desenharia alguma coisa na cabeca (o `Bald` do catalogo nao tem folha)
		List<string> Penteados(string molde)
		{
			var vistos = new List<string>();
			for (int i = 0; i < Lugares; i++)
			{
				if (NascerNpc(molde, ZonaDaBancadaDeProjetil, chao, (ulong)(23_100 + 37 * i)) is not { } c) { vistos.Add("(nao nasceu)"); continue; }
				try { vistos.Add(c.Visual.Cabelo + (_visual!.SpriteDoCabelo(c.Visual.Cabelo) != null ? "*" : "")); }
				finally { RemoverNpc(c); }
			}
			return vistos;
		}
		static string Resumo(List<string> vistos) => string.Join(", ", vistos.GroupBy(v => v).Select(g => $"{g.Key} x{g.Count()}"));

		AfirmarGin("I0. (montagem) o catalogo tem o penteado `Bald`, e ele nao desenha nada na cabeca (sem folha)",
				  _visual!.Cabelos.Exists(c => c.Nome == "Bald") && _visual.SpriteDoCabelo("Bald") == null);

		foreach ((string rotulo, string molde, string quem) in new[]
		{
			("I1", "cui", "O CUI"), ("I2", "guldo", "O GULDO"), ("I3", "burter", "O BURTER"), ("I4", "ginyu", "O GINYU"),
			("I5", "soldado_do_freeza", "OS SOLDADOS DO FREEZA"),
		})
		{
			List<string> vistos = Penteados(molde);
			AfirmarGin($"{rotulo}. **{quem} CARECA** (*\"... n deveriam ter cabelo\"*): nos {Lugares} nascimentos, o `Bald` e nada desenhado na cabeca",
					  vistos.Count == Lugares && vistos.All(v => v == "Bald"), Resumo(vistos));
		}

		List<string> jeice = Penteados("jeice"), recoome = Penteados("recoome");
		var povo = new List<string>();
		if (_moldes!.Get(MoldeDoHabitanteComum) is { } comum)
			for (int i = 0; i < Lugares; i++) povo.Add(AparenciaDeNpc(comum, "Alien", "Male", (ulong)(23_500 + 41 * i)).Cabelo);
		int penteadosDoPovo = povo.Distinct().Count(c => c != "Bald");
		AfirmarGin("I6. CONTRA-EXEMPLO: o Jeice (o `Kylin` branco) e o Recoome (o `Kid Gohan` laranja) continuam com o cabelo do pedido 230, e o povo "
				  + "Alien continua sorteando o dele -- o careca e do molde, e nao da raca",
				  jeice.Count == Lugares && jeice.All(v => v == "Kylin*") && recoome.Count == Lugares && recoome.All(v => v == "Kid Gohan*")
				  && penteadosDoPovo >= 8,
				  $"Jeice {Resumo(jeice)}; Recoome {Resumo(recoome)}; povo Alien: {penteadosDoPovo} penteados diferentes em {povo.Count}");
	}
}
