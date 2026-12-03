using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// AS PORTAS DE PALCO DO ROBO `--diagtempo` (2026-11-05, o pedido 230): o fotografo num corredor limpo da Terra, o Guldo que nasce ja parando
/// o tempo (pela porta de producao, `PararOTempo`) e que sai de cena quando o tempo volta; e, pro robo `--diagginyu`, o Guldo da fila sem
/// folego (aquele robo e da fila e da ordem, nao do tempo parado). O resto e o jogo rodando: a IA do Guldo anda, o tique solta o tempo.
/// </summary>
public partial class GameServer
{
	private int _guldoDoPalcoTP;
	private double _paradaDoPalcoTP;

	/// <summary>Os segundos DO MUNDO desde que o Guldo do palco parou o tempo (o robo compara com os do relogio de parede).</summary>
	internal double PalcoTP_SegundosDaParada() => _relogioDoMundo - _paradaDoPalcoTP;

	/// <summary>O tempo esta parado em algum planeta agora?</summary>
	internal bool PalcoTP_TempoParado() => _temposParados.Count > 0;

	/// <summary>O fotografo no meio de um corredor limpo da Terra, forte (o Guldo solto bateria nele), sem NPC a vinte tiles.</summary>
	internal bool PalcoTP_Preparar(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return false;
		const float T = ZoneCollision.TileSize;
		_pjMapa = MapaDaZonaOuCatalogo(ZonaDaBancadaDeProjetil);
		Vec2 chao = CorredorLivre(16);
		MoveToZone(id, ZonaDaBancadaDeProjetil, chao + new Vec2(6 * T, 0));
		pl.Ficha.BP = 1e9;
		pl.Ficha.Ki = pl.Ficha.MaxKi;
		foreach (ServerPlayer c in ZoneList(pl.Zone.Hash).ToList())
			if (!EhJogador(c) && (c.Pos - pl.Pos).Length < 20 * T) RemoverNpc(c);
		return true;
	}

	/// <summary>O GULDO NASCE A QUATRO TILES DO FOTOGRAFO e para o tempo na hora. Devolve o id dele, ou 0.</summary>
	internal int PalcoTP_GuldoParaOTempo(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return 0;
		const float T = ZoneCollision.TileSize;
		Vec2 alvo = pl.Pos + new Vec2(4 * T, 0);
		Vec2 onde = MapaDaZonaOuCatalogo(pl.Zone)?.PontoLivrePerto(alvo) ?? alvo;
		if (NascerNpc("guldo", pl.Zone, onde, 9_330) is not { } guldo) return 0;
		_guldoDoPalcoTP = guldo.Id;
		_paradaDoPalcoTP = _relogioDoMundo;
		PararOTempo(guldo, pl);
		return guldo.Id;
	}

	/// <summary>O Guldo do palco sai (o tempo ja voltou): solto, ele bateria no fotografo antes da prova do passo.</summary>
	internal void PalcoTP_TirarOGuldo()
	{
		if (_players.TryGetValue(_guldoDoPalcoTP, out ServerPlayer? g)) RemoverNpc(g);
		_folegoVoltaEm.Remove(_guldoDoPalcoTP);
		_guldoDoPalcoTP = 0;
	}

	/// <summary>(o robo `--diagginyu`) Quem para o tempo, entre os chefes no mundo, fica sem folego pelo robo inteiro.</summary>
	internal void PalcoTP_GuldoSemFolego()
	{
		foreach (ServerPlayer c in ChefesNoMundo())
			if (c.Papel?.Molde is { ParaOTempo: true }) _folegoVoltaEm[c.Id] = _relogioDoMundo + 1e6;
	}
}
