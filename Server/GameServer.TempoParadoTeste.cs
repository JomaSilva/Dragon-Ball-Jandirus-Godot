using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// A BANCADA `--tempoteste` (2026-11-05, o pedido 230): O TEMPO PARADO DO GULDO -- *"ele para o tempo no planeta [...] ao parar o tempo so
/// ele pode se mover, mais nada se move (beam, ki nem nada) porem ele tem um cooldown de 10 segundos pq fica sem folego"*, *"3 segundos"*.
/// Na TERRA, no corredor livre das bancadas de projetil (o tiro voa sem bater em arvore): o jogador entra pela porta, o Guldo a quatro tiles,
/// o Recoome e um atirador mais longe. Antes de o tempo parar, o tiro, o Recoome e o jogador andam (a contraprova de cada parada); o Guldo
/// para o tempo pelo tique da IA dele; parado, nada anda e o jogador nao age -- so o Guldo, sem golpe; o outro planeta (Namek) segue; no
/// prazo o tempo volta e tudo anda de novo; sem folego por 10 s, e caido o tempo volta na hora.
/// </summary>
public partial class GameServer
{
	private const string ContaDaBancadaTempo = "bancada_tempo_ag";
	private bool _tempoRodando, _tempoJaRodou;
	private int _tpOk, _tpFalhou;

	private void AfirmarTp(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _tpOk++; GD.Print($"[tempo]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _tpFalhou++; GD.PrintErr($"[tempo]   FALHA {nome}   [{detalhe}]"); }
	}

	public void RodarBancadaDoTempoParado(int porta)
	{
		if (_tempoRodando || _tempoJaRodou) return;
		_tempoRodando = _tempoJaRodou = true;
		_tpOk = _tpFalhou = 0;
		GD.Print("[tempo] ================ O TEMPO PARADO DO GULDO (dono, 2026-11-05, o pedido 230) ================");

		var cli = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, cli);
		ServerPlayer? pl = null;
		var corpos = new List<ServerPlayer>();
		double bpGuardado = 0;
		ZoneKey zonaGuardada = default;
		Vec2 posGuardada = default;
		EscutaDeEfeitos = [];
		try
		{
			pl = mesa.EntraNoMundo(cli, ContaDaBancadaTempo, "Kakarotto");
			AfirmarTp("(montagem) o cliente entra pela porta e e jogador; ha moldes", pl != null && EhJogador(pl) && _moldes != null);
			if (pl == null || _moldes == null) return;
			bpGuardado = pl.Ficha.BP;
			zonaGuardada = pl.Zone;
			posGuardada = pl.Pos;
			ODadoDoGuldo();
			ATerraParada(pl, corpos);
		}
		catch (Exception e)
		{
			AfirmarTp("a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			foreach (ServerPlayer c in corpos)
				if (_players.ContainsKey(c.Id)) RemoverNpc(c);
			_temposParados.Clear();
			_folegoVoltaEm.Clear();
			EscutaDeEfeitos = null;
			if (pl != null)
			{
				pl.Ficha.BP = bpGuardado;
				if (!pl.Zone.Equals(zonaGuardada)) MoveToZone(pl.Id, zonaGuardada, posGuardada);
			}
			LimparTudoDaBancada();
			mesa.Fecha();
			if (_store != null)
				try
				{
					string caminho = System.IO.Path.Combine(_store.Pasta, ContaDaBancadaTempo + ".json");
					if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
				}
				catch { }
			_tempoRodando = false;
			GD.Print($"[tempo] ================ {_tpOk} OK, {_tpFalhou} FALHA(S) ================");
		}
	}

	// =====================================================================
	// A. O DADO
	// =====================================================================
	private void ODadoDoGuldo()
	{
		string[] outros = ["cui", "recoome", "burter", "jeice", "ginyu", "freeza_namek"];
		bool guldo = _moldes!.Get("guldo") is { ParaOTempo: true };
		bool nenhumOutro = outros.All(m => _moldes.Get(m) is { ParaOTempo: false });
		AfirmarTp("A1. **SO O GULDO PARA O TEMPO** (*\"guldo (ele para o tempo no planeta [...])\"*): o molde dele tem `paraOTempo`, e o dos outros das "
				  + "Forcas Ginyu, do Cui e do Freeza nao", guldo && nenhumOutro, $"guldo {guldo}; os outros sem {nenhumOutro}");
		AfirmarTp("A2. **TRES SEGUNDOS PARADO, DEZ SEM FOLEGO** (*\"3 segundos\"*, *\"cooldown de 10 segundos pq fica sem folego\"*)",
				  SegundosDoTempoParado == 3 && SegundosSemFolego == 10, $"{SegundosDoTempoParado} s parado; {SegundosSemFolego} s sem folego");
	}

	// =====================================================================
	// B-G. A TERRA PARADA
	// =====================================================================
	private void ATerraParada(ServerPlayer pl, List<ServerPlayer> corpos)
	{
		const float T = ZoneCollision.TileSize;
		ZoneKey terra = ZonaDaBancadaDeProjetil, namek = ZoneKey.Premade("Namek");
		_pjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDeProjetil);   // sem o mapa o `CorredorLivre` devolve um ponto na borda (como nas outras bancadas)
		Vec2 chao = CorredorLivre(30);
		MoveToZone(pl.Id, terra, chao + new Vec2(10 * T, 0));
		pl.Ficha.BP = 1e9;   // o Recoome bate nele quando o tempo volta: forte assim, ele nao cai e a ultima parada ainda tem alvo
		pl.Ficha.KO = false;
		pl.Ficha.dead = false;
		ServerPlayer? Nascer(string molde, ZoneKey z, Vec2 onde, ulong semente)
		{
			ServerPlayer? c = NascerNpc(molde, z, onde, semente);
			if (c != null) corpos.Add(c);
			return c;
		}
		ServerPlayer? guldo = Nascer("guldo", terra, chao + new Vec2(14 * T, 0), 9_301);
		ServerPlayer? recoome = Nascer("recoome", terra, chao + new Vec2(4 * T, 0), 9_302);
		// O ATIRADOR A LESTE DE TODOS, atirando pro leste: no c1 ele ficava na ponta oeste e o tiro dele nocauteou o Recoome no caminho
		ServerPlayer? atirador = Nascer("soldado_do_freeza", terra, chao + new Vec2(17 * T, 0), 9_303);
		Vec2 longeEmNamek = MapaDaZonaOuCatalogo(namek)?.PontoLivrePerto(new Vec2(60 * T, 60 * T)) ?? new Vec2(60 * T, 60 * T);
		ServerPlayer? deNamek = Nascer("soldado_do_freeza", namek, longeEmNamek, 9_304);
		if (guldo?.Cerebro == null || recoome?.Cerebro == null || atirador == null || deNamek == null)
		{
			AfirmarTp("(montagem) o Guldo, o Recoome, o atirador e o soldado de Namek nascem pela porta dos NPCs, os dois primeiros com cerebro", false,
					  $"guldo {guldo?.Cerebro != null}; recoome {recoome?.Cerebro != null}; atirador {atirador != null}; namek {deNamek != null}");
			return;
		}
		atirador.Cerebro = null;   // estatua: so o tiro dele importa
		_folegoVoltaEm[guldo.Id] = _relogioDoMundo + 1e6;   // o Guldo so para o tempo quando a bancada deixa

		void Ticar(ServerPlayer npc, int vezes)
		{
			for (int i = 0; i < vezes; i++)
			{
				_zonasComGente.Add(terra.Hash);
				TicarUmCorpo(npc, 0.1, 0.1);
			}
		}
		void TicarTiros(int vezes)
		{
			for (int i = 0; i < vezes; i++) TickDosProjeteis(Protocol.TickSeconds);
		}
		float PassoDoJogador()
		{
			Vec2 de = pl.Pos;
			pl.LastInputMs = NowMs() - 500;
			byte flags = (byte)((byte)Facing.East | Protocol.InputAndando);
			AplicarInput(pl, pl.SeqInput + 1, (uint)RelogioDeQuadrosMs(), de + new Vec2(12, 0), flags);
			float andou = (pl.Pos - de).Length;
			CravarPosicao(pl, de);
			return andou;
		}

		// ---- B0. a contraprova de cada parada: antes de o tempo parar, o tiro, o Recoome e o jogador andam ----
		Projetil tiro = Disparar(atirador, new ReceitaDeProjetil { Tipo = TipoDeProjetil.Blast, BaseDano = 1, Velocidade = 2, AlcanceTiles = 20 },
								 rumoDado: new Vec2(1, 0));
		Vec2 tiroDe = tiro.Pos;
		TicarTiros(3);
		float tiroAntes = (tiro.Pos - tiroDe).Length;
		// A IA DO RECOOME PELO CONTADOR DE DECISOES (`_decisoesDaMente`, um por tique que passa da plateia): no c2 ele nao andou nem antes nem
		// depois -- a IA de chefe luta de longe, com a Onda de Ki --, e o passo nao separa a IA ligada da parada
		Vec2 recoomeDe = recoome.Pos;
		long pensouDe = _decisoesDaMente;
		Ticar(recoome, 30);
		long recoomePensou = _decisoesDaMente - pensouDe;
		float recoomeAntes = (recoome.Pos - recoomeDe).Length;
		float jogadorAntes = PassoDoJogador();
		AfirmarTp("B0. (a contraprova) **ANTES DE O TEMPO PARAR, TUDO ANDA**: o tiro voa, a IA do Recoome pensa a cada tique e o passo do jogador vale",
				  tiro.Vivo && tiroAntes > 1 && recoomePensou >= 30 && jogadorAntes > 6,
				  $"tiro {tiroAntes:0.#} px (vivo {tiro.Vivo}); Recoome pensou {recoomePensou}x e andou {recoomeAntes / T:0.##} tiles; jogador {jogadorAntes:0.#} px");

		// ---- B1. o Guldo para o tempo, pelo tique da IA dele ----
		_folegoVoltaEm.Remove(guldo.Id);
		EscutaDeEfeitos!.Clear();
		Ticar(guldo, 1);
		bool parado = _temposParados.TryGetValue(terra.Hash, out TempoParado? tp) && tp.Quem == guldo.Id && tp.Alvo == pl.Id;
		bool efeito = EscutaDeEfeitos.Exists(e => e.Quem == pl.Id && e.Id == Protocol.EfeitoDoTempoParado && e.Ms < 0);
		AfirmarTp("B1. **O GULDO PARA O TEMPO** com o jogador a quatro tiles, pelo tique da IA dele -- e o jogador do planeta recebe o efeito (a tela "
				  + "marrom e o passo parado no cliente)", parado && efeito && tp!.Ate - _relogioDoMundo is > 2.9 and <= 3.0,
				  $"parado {parado}; efeito {efeito}; dura {(tp != null ? tp.Ate - _relogioDoMundo : 0):0.##} s");
		if (!parado) return;

		// ---- C. parado, nada anda e o jogador nao age -- so o Guldo ----
		float jogadorParado = PassoDoJogador();
		AfirmarTp("C1. **O JOGADOR NAO ANDA** (*\"so ele pode se mover\"*): o mesmo pacote de passo que andava agora nao move o corpo",
				  jogadorParado < 0.5f, $"{jogadorParado:0.#} px");

		NetDataReader Leitor(Action<NetDataWriter> escrever)
		{
			var w = new NetDataWriter();
			escrever(w);
			return new NetDataReader(w.CopyData());
		}
		bool golpe = TempoParadoRecusa(pl, Protocol.C2S.Action, Leitor(w => w.Put((byte)0)));
		bool guardaSobe = TempoParadoRecusa(pl, Protocol.C2S.Guard, Leitor(w => w.Put(true)));
		bool guardaDesce = TempoParadoRecusa(pl, Protocol.C2S.Guard, Leitor(w => w.Put(false)));
		bool tecnica = TempoParadoRecusa(pl, Protocol.C2S.Habilidade, Leitor(w => w.Put("Ki_Wave")));
		AfirmarTp("C2. **...NEM AGE**: o golpe, a guarda que sobe e a tecnica sao recusados -- so o gesto de desligar (a guarda que desce) passa",
				  golpe && guardaSobe && tecnica && !guardaDesce, $"golpe {golpe}; guarda sobe {guardaSobe}; tecnica {tecnica}; guarda desce {guardaDesce}");

		Vec2 recoomeParadoDe = recoome.Pos;
		long pensouParadoDe = _decisoesDaMente;
		Ticar(recoome, 30);
		long recoomePensouParado = _decisoesDaMente - pensouParadoDe;
		float recoomeParado = (recoome.Pos - recoomeParadoDe).Length;
		AfirmarTp("C3. **O NPC NAO PENSA NEM ANDA**: trinta tiques da IA do Recoome e nenhuma decisao, nem um passo",
				  recoomePensouParado == 0 && recoomeParado < 0.5f, $"pensou {recoomePensouParado}x; andou {recoomeParado:0.#} px");

		Vec2 tiroParadoDe = tiro.Pos;
		double vidaDe = tiro.VidaRestante;
		TicarTiros(10);
		float tiroParado = (tiro.Pos - tiroParadoDe).Length;
		AfirmarTp("C4. **O TIRO DE KI PARA NO AR** (*\"mais nada se move (beam, ki nem nada)\"*): dez tiques e ele nao sai do lugar nem gasta a vida",
				  tiro.Vivo && tiroParado < 0.01f && tiro.VidaRestante == vidaDe, $"{tiroParado:0.##} px; vida {vidaDe:0.##} -> {tiro.VidaRestante:0.##}; vivo {tiro.Vivo}");

		Vec2 guldoDe = guldo.Pos;
		double vidaDoJogador = pl.Ficha.HP;
		int tirosAntes = ProjeteisDaZona(terra.Hash).Count;
		Ticar(guldo, 10);
		float guldoAndou = (guldo.Pos - guldoDe).Length;
		bool semTiro = ProjeteisDaZona(terra.Hash).Count == tirosAntes, semGolpe = pl.Ficha.HP >= vidaDoJogador;
		AfirmarTp("C5. **SO O GULDO SE MOVE** -- e vai pras costas do jogador, sem golpe nem tiro (nada sai da mao dele com o tempo parado)",
				  guldoAndou >= T && (tp!.Destino - guldo.Pos).Length < (tp.Destino - guldoDe).Length && semTiro && semGolpe,
				  $"andou {guldoAndou / T:0.##} tiles; ate o destino {(tp!.Destino - guldoDe).Length / T:0.#} -> {(tp.Destino - guldo.Pos).Length / T:0.#} tiles; "
				  + $"sem tiro {semTiro}; sem golpe {semGolpe}");

		bool namekSegue = !TempoParadoPara(deNamek) && !TempoParadoNaZonaDoHash(namek.Hash);
		bool terraParada = TempoParadoPara(recoome) && TempoParadoNaZonaDoHash(terra.Hash) && !TempoParadoPara(guldo);
		AfirmarTp("F1. **O TEMPO PARA NO PLANETA DELE, E SO NELE** (*\"ele para o tempo no planeta\"*): na Terra o Recoome e os tiros estao parados e o "
				  + "Guldo nao; em Namek, nada parou", namekSegue && terraParada, $"Namek segue {namekSegue}; Terra parada {terraParada}");

		// ---- D. no prazo, o tempo volta ----
		EscutaDeEfeitos.Clear();
		_relogioDoMundo += SegundosDoTempoParado + 0.1;
		TickDoTempoParado();
		bool voltou = !_temposParados.ContainsKey(terra.Hash);
		bool efeitoSaiu = EscutaDeEfeitos.Exists(e => e.Quem == pl.Id && e.Id == Protocol.EfeitoDoTempoParado && e.Ms == 0);
		bool semFolego = _folegoVoltaEm.TryGetValue(guldo.Id, out double volta) && volta - _relogioDoMundo is > 9.9 and <= 10.0;
		AfirmarTp("D1. **EM TRES SEGUNDOS O TEMPO VOLTA**: o efeito sai do jogador, e o Guldo fica sem folego por dez", voltou && efeitoSaiu && semFolego,
				  $"voltou {voltou}; efeito saiu {efeitoSaiu}; sem folego {semFolego}");

		Vec2 tiroVoltaDe = tiro.Pos;
		TicarTiros(3);
		float tiroVolta = (tiro.Pos - tiroVoltaDe).Length;
		Vec2 recoomeVoltaDe = recoome.Pos;
		long pensouVoltaDe = _decisoesDaMente;
		Ticar(recoome, 30);
		long recoomePensouVolta = _decisoesDaMente - pensouVoltaDe;
		float recoomeVolta = (recoome.Pos - recoomeVoltaDe).Length;
		float jogadorVolta = PassoDoJogador();
		AfirmarTp("D2. **...E TUDO ANDA DE NOVO**: o tiro segue de onde parou, a IA do Recoome volta a pensar e o passo do jogador vale",
				  tiroVolta > 1 && recoomePensouVolta >= 30 && jogadorVolta > 6,
				  $"tiro {tiroVolta:0.#} px; Recoome pensou {recoomePensouVolta}x e andou {recoomeVolta / T:0.##} tiles; jogador {jogadorVolta:0.#} px");

		// ---- E. sem folego por dez segundos ----
		_relogioDoMundo += 5;
		Ticar(guldo, 1);
		bool cedo = _temposParados.ContainsKey(terra.Hash);
		_relogioDoMundo += 5.2;
		Ticar(guldo, 1);
		bool deNovo = _temposParados.TryGetValue(terra.Hash, out TempoParado? tp2) && tp2.Quem == guldo.Id;
		AfirmarTp("E1. **SEM FOLEGO POR DEZ SEGUNDOS** (*\"porem ele tem um cooldown de 10 segundos pq fica sem folego\"*): cinco segundos depois ele ainda "
				  + "nao para o tempo; passados os dez, para de novo", !cedo && deNovo, $"aos 5 s {cedo}; aos 10,2 s {deNovo}");

		// ---- G. caido, o tempo volta na hora ----
		if (deNovo)
		{
			EscutaDeEfeitos.Clear();
			guldo.Ficha.KO = true;
			TickDoTempoParado();
			bool soltou = !_temposParados.ContainsKey(terra.Hash) && EscutaDeEfeitos.Exists(e => e.Quem == pl.Id && e.Ms == 0);
			guldo.Ficha.KO = false;
			AfirmarTp("G1. **O GULDO CAI E O TEMPO VOLTA NA HORA** (o folego dele nao segura o planeta caido)", soltou, $"soltou {soltou}");
		}
	}
}
