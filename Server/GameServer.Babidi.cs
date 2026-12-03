using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// (2026-11-13, o pedido 232h e 232i) O BABIDI ATRAS DO FAT BOO. O dono: *"babidi enquanto o boo esta no fat boo, vai seguir o majin boo, mas
/// ele n é atacavel (vibe meio whis com o bills) , ao quando fat boo virar evil boo etc o jogo fala q o majin boo matou o babidi"*. Os numeros
/// e as frases moram no Core (<see cref="SagaDoBuu.MoldeDoBabidi"/> e vizinhos); aqui mora o corpo dele:
///
///   * ELE EXISTE ENQUANTO O BOO DA CADEIA ESTA NO MUNDO NO DEGRAU GORDO (<see cref="TickDoBabidi"/>, 1 Hz, dentro do `TickDoBoo`): nasce ao
///     lado do Boo quando ele desperta (o mundo ouve a frase dele) e volta calado pro lado dele depois de um reinicio -- nada vai pro disco;
///   * SEGUE O BOO (<see cref="SeguindoOBoo"/>, o ramo dele no tique da IA, antes de qualquer decisao): fica a um tile e meio dele, do lado em
///     que ja esta, olhando pra ele; voa quando o Boo voa e pousa pelo pouso de todo corpo quando ele pousa (<see cref="NaAlturaDoBoo"/>);
///     ficou pra tras de vez, reaparece ao lado dele. Nao tem presa, nao bate, nao atira -- e nao e presa de fera nenhuma (`PresaDaFera`);
///   * NADA O ATINGE: o escudo (o gancho `CombatState.EmCinematica`, o do Whis ao lado do Bills -- o golpe nem encosta; o campo
///     `Invulneravel` nao serve, o tique racial o reescreve em todo corpo) e, por baixo, o corpo que nao se fere nem cai (`NaoSeFere`: o
///     arremessado que bate nele nao pergunta se da pra tocar, e o baque -- o `Espalhar` -- respeita quem nao se fere). E de saga
///     (`PapelDeNpc.DaSaga`): nao sai do planeta, nao vai pro pote,
///     ninguem o leva. E o Ki dele nao acaba (`Fighter.KiDeChefe`): o voo ao lado do Boo nao cai por exaustao;
///   * NA DIVISAO O BOO O MATA (<see cref="MatarOBabidi"/>, chamado pelo `DividirOBoo`): ele sai do mundo e o mundo ouve a
///     <see cref="SagaDoBuu.FraseDaMorteDoBabidi"/>, antes da frase da divisao. Sem Fat Boo da cadeia no mundo (a saga pulada pelo admin, o
///     Boo removido), ele sai calado.
///
/// O Boo que volta no Inferno, o vilao solto e o invasor nao tem Babidi: a regra e do Boo da CADEIA (`EhOBooDaSaga`), como a neutralidade.
/// </summary>
public partial class GameServer
{
	/// <summary>O corpo do Babidi no mundo (pela REFERENCIA -- id se reusa). So memoria: depois de um reinicio o tique o poe de volta.</summary>
	private ServerPlayer? _babidi;

	/// <summary>O Babidi que esta no mundo agora, ou nulo.</summary>
	private ServerPlayer? BabidiNoMundo() =>
		_babidi is { } b && _players.TryGetValue(b.Id, out ServerPlayer? c) && ReferenceEquals(c, b) && !b.Ficha.dead ? b : null;

	/// <summary>(bancada e palco) O id do Babidi que esta no mundo, ou zero.</summary>
	internal int BabidiDeTeste => BabidiNoMundo()?.Id ?? 0;

	/// <summary>O Fat Boo da cadeia, no mundo e vivo -- quem o Babidi segue. Nulo = nao ha.</summary>
	private (EstadoDoChefe Ec, ServerPlayer Boo)? OFatBooDaCadeia()
	{
		foreach (EloDaSaga elo in _cadeia)
		{
			if (_sagas.Do(elo.Id) is not { Fase: FaseDaSaga.EmCurso } est) continue;
			foreach (EstadoDoChefe ec in est.Chefes)
				if (ec.Fase == FaseDoChefe.NoMundo && string.Equals(ec.Molde, SagaDoBuu.Molde, StringComparison.OrdinalIgnoreCase)
					&& _players.TryGetValue(ec.Corpo, out ServerPlayer? boo) && !boo.Ficha.dead && BooNeutro(boo))
					return (ec, boo);
		}
		return null;
	}

	// =====================================================================
	// O TIQUE (1 Hz)
	// =====================================================================
	/// <summary>
	/// Com o Fat Boo da cadeia no mundo, o Babidi esta ao lado dele: nasce se nao esta, e reaparece ao lado se ficou pra tras de vez (longe
	/// demais, ou noutra zona). Sem o Fat Boo, ele sai calado -- quem anuncia a morte dele e a divisao (<see cref="MatarOBabidi"/>).
	/// </summary>
	private void TickDoBabidi()
	{
		if (OFatBooDaCadeia() is not { } gordo) { TirarOBabidi(); return; }
		if (BabidiNoMundo() is not { } b) { NascerOBabidi(gordo.Ec, gordo.Boo); return; }

		float longe = SagaDoBuu.TilesPraOBabidiSaltar * ZoneCollision.TileSize;
		if (!b.Zone.Equals(gordo.Boo.Zone))
		{
			// o corpo de saga nao troca de zona: ele sai daqui e nasce de novo ao lado do Boo
			TirarOBabidi();
			NascerOBabidi(gordo.Ec, gordo.Boo);
		}
		else if ((b.Pos - gordo.Boo.Pos).LengthSquared > longe * longe)
		{
			Transportar(b, b.Zone, AoLadoDoBoo(gordo.Boo));
			NaAlturaDoBoo(b, gordo.Boo);   // ele reaparece no ar se o Boo esta no ar: o ponto pode ser sobre a agua
		}
	}

	/// <summary>
	/// O ponto livre a um tile e meio a oeste do Boo -- onde o Babidi aparece. COM O BOO NO AR SOBRE A AGUA o ponto e o proprio lado dele: agua
	/// nao serve de chao, e a terra firme mais perto pode estar alem do salto -- o Babidi ia parar na margem a cada segundo. Ele chega no ar,
	/// como o Boo (<see cref="NaAlturaDoBoo"/>).
	/// </summary>
	private Vec2 AoLadoDoBoo(ServerPlayer boo)
	{
		Vec2 lado = boo.Pos + new Vec2(-SagaDoBuu.TilesDoBabidiAoBoo * ZoneCollision.TileSize, 0);
		ZoneCollision? mapa = MapaDaZonaOuCatalogo(boo.Zone);
		if (boo.Voando && mapa != null && mapa.EhAguaEm(lado) && !mapa.BlockedAt(lado)) return lado;
		return mapa?.PontoLivrePerto(lado) ?? lado;
	}

	/// <summary>
	/// O Babidi no ar quando o Boo esta no ar, na altura dele. COM O BOO NO CHAO SO O VOO DELE DESLIGA: a altura nao e escrita aqui -- ele
	/// desce pelo `TickDoVoo` dele, e o pouso de producao (`DescerAte`) desvia pro chao livre mais perto quem pousaria sobre a agua ou
	/// dentro de pedra. Escrita a altura zero direto, o Boo que pousava na margem (o cerebro dele nao desce sobre a agua) deixava o Babidi,
	/// um tile e meio atras, A PE EM CIMA DO LAGO: a pe a agua barra, e ele ficava parado la ate o Boo passar do limite do salto.
	/// </summary>
	private static void NaAlturaDoBoo(ServerPlayer babidi, ServerPlayer boo)
	{
		babidi.Voando = boo.Voando;
		if (boo.Voando || boo.Altitude > 0f) babidi.Altitude = boo.Altitude;
	}

	private void NascerOBabidi(EstadoDoChefe ec, ServerPlayer boo)
	{
		if (_moldes?.Get(SagaDoBuu.MoldeDoBabidi) == null) return;   // o dado sem o molde dele: a saga segue sem o Babidi
		ServerPlayer? b = NascerNpc(SagaDoBuu.MoldeDoBabidi, boo.Zone, AoLadoDoBoo(boo), ++_lugarDasSagas);
		if (b?.Papel == null) return;

		b.Papel.DaSaga = true;
		// O ESCUDO MORA NO GANCHO DA CINEMATICA, como o do Whis ao lado do Bills (`GameServer.Bills.cs`): o campo `Invulneravel` nao serve -- o
		// tique racial (`EscreverOEfeitoRacial`) o reescreve em todo corpo, e o escudo cairia um tique depois do nascimento. O gancho so
		// alimenta o `Blindado`: o passo do corpo le o `EmCena`, e ele continua andando atras do Boo
		b.Combate.EmCinematica = () => true;
		b.Combate.NaoSeFere = true;
		b.Combate.Letal = false;
		b.Ficha.KiDeChefe = true;   // o Ki dele nao acaba, como o de todo chefe de saga: o voo ao lado do Boo nao cai por exaustao
		NaAlturaDoBoo(b, boo);
		_babidi = b;

		// SO NA ESTREIA (o Boo acabou de despertar) o mundo ouve: depois de um reinicio ele so esta voltando pro lado do Boo
		bool estreia = ec.SegundosNoDegrau <= SagaDoBuu.SegundosDaEstreiaDoBabidi;
		if (estreia) AnunciarNoMundo(SagaDoBuu.FraseDoBabidi);
		GD.Print($"[server] SAGA DO BOO: o Babidi {(estreia ? "saiu da nave e segue" : "voltou pro lado d")}o Fat Boo em {boo.Zone.Name}");
	}

	/// <summary>Tira o Babidi do mundo, calado.</summary>
	private void TirarOBabidi()
	{
		if (_babidi is not { } b) return;
		_babidi = null;
		if (_players.TryGetValue(b.Id, out ServerPlayer? c) && ReferenceEquals(c, b)) RemoverNpc(b);
	}

	/// <summary>A DIVISAO: *"o jogo fala q o majin boo matou o babidi"*. Chamado pelo `DividirOBoo`, antes da cena e da frase dela.</summary>
	private void MatarOBabidi()
	{
		if (BabidiNoMundo() == null) return;
		TirarOBabidi();
		AnunciarNoMundo(SagaDoBuu.FraseDaMorteDoBabidi);
		GD.Print("[server] SAGA DO BOO: o Boo matou o Babidi");
	}

	// =====================================================================
	// O PASSO (o tique da IA)
	// =====================================================================
	/// <summary>
	/// O RAMO DO BABIDI NO `TicarUmCorpo`, antes de qualquer decisao: devolve verdade quando este corpo e ele (e ai ja o moveu). Ele anda ate
	/// um tile e meio do Boo pelo lado em que ja esta -- sem dar a volta quando o Boo vira --, para e olha pra ele; no ar quando o Boo esta
	/// no ar. Sem Fat Boo na zona, fica parado: o tique de 1 Hz o tira ou o traz.
	/// </summary>
	private bool SeguindoOBoo(ServerPlayer npc, double dt)
	{
		if (!ReferenceEquals(npc, _babidi)) return false;
		if (OFatBooDaCadeia() is not { } gordo || !gordo.Boo.Zone.Equals(npc.Zone)) { LargarOInput(npc); return true; }

		ServerPlayer boo = gordo.Boo;
		NaAlturaDoBoo(npc, boo);
		Vec2 dele = npc.Pos - boo.Pos;
		Vec2 lado = dele.LengthSquared > 1 ? dele.Normalized() : new Vec2(-1, 0);
		AndarAteAEspera(npc, boo.Pos + lado * (SagaDoBuu.TilesDoBabidiAoBoo * ZoneCollision.TileSize), boo, dt, SagaDoBuu.FolgaDoBabidiEmTiles);
		return true;
	}
}
