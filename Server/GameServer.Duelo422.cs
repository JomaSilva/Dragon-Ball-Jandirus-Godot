using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public partial class GameServer
{
	// (2026-12-17, o pedido 422) A lista so existe durante a luta. O primeiro luta e os outros assistem por ordem de chegada.
	private readonly List<ServerPlayer> _fila422 = [];
	private ServerPlayer? _chefe422;
	private long _fim422;
	private bool _voltando422;

	private static bool Assiste422(ServerPlayer p) => p.Observador422 && Arenas422.Escura(p.Zone);
	private static bool SoExcesso422(ServerPlayer p) => p.Papel?.Molde.Id == "yakon";
	private static bool RecusaPlateia422(ServerPlayer p, Protocol.C2S comando) =>
		Assiste422(p) && comando is not (Protocol.C2S.Verbo or Protocol.C2S.Chat or Protocol.C2S.Voz or Protocol.C2S.VozDeRadio
			or Protocol.C2S.Ping or Protocol.C2S.InputState or Protocol.C2S.VisorScouter);

	private bool DaVez422(ServerPlayer p) => _fila422.Count > 0 && _fila422[0] == p;
	private Vec2 LugarDaLuta422(bool escura, int vez)
	{
		const int t = ZoneCollision.TileSize;
		Vec2 centro = Arenas422.Centro(escura);
		if (vez == 0) return centro + new Vec2(3 * t, 0);
		// (2026-12-17, o pedido 422) O lugar deixado por um espectador volta a ficar livre sem empurrar os demais.
		for (int i = 0; i < 105; i++)
		{
			var assento = centro + new Vec2((i % 15 / 2 + 1) * (i % 2 == 0 ? 1 : -1) * t, (3 + i / 15) * t);
			if (!_fila422.Exists(p => p.Observador422 && p.Pos.Equals(assento))) return assento;
		}
		return centro + new Vec2(0, 3 * t);
	}

	private void EntrarNoDuelo422(ServerPlayer pl)
	{
		if (!EhJogador(pl) || !pl.Zone.Equals(SpawnZone) || pl.Ficha.KO || pl.Ficha.dead || _fila422.Contains(pl)) return;
		string etapa = EtapaDaNave422();
		if (_fim422 != 0 || etapa is not ("pui_pui" or "yakon" or "dabura"))
		{
			Avisar(pl, "A nave do Babidi está fechada.");
			return;
		}
		bool escura = etapa == "yakon";
		if (_fila422.Count > 0 && (!escura || _chefe422?.Papel?.Molde.Id != etapa))
		{
			Avisar(pl, "Aguarde. Pui Pui já está em duelo.");
			return;
		}
		if (etapa == "dabura")
		{
			ChamarChefe422(etapa);
			return;
		}

		if (_chefe422 == null) _chefe422 = ChamarChefe422(etapa);
		if (_chefe422 is not { } chefe || chefe.Ficha.dead || chefe.Ficha.KO || !chefe.Zone.Equals(Arenas422.Zona(escura))) return;
		int vez = _fila422.Count;
		pl.VoltaDaNave422 = pl.Pos;
		pl.Observador422 = vez != 0;
		_fila422.Add(pl);
		LargarOInput(pl);
		MoveToZone(pl.Id, chefe.Zone, LugarDaLuta422(escura, vez));
		if (!pl.Zone.Equals(chefe.Zone)) { Retirar422(pl); return; }
		pl.Facing = vez == 0 ? Facing.West : Facing.North;
		if (vez > 0)
			Avisar(pl, "Você está assistindo. Se o lutador cair ou sair, o próximo da fila assume. Use E para sair.");
		else if (escura)
			Avisar(pl, "É sua vez. Transforme-se e segure C para atrair Yakon. Durante a sucção, carregue Ki ou mude de forma para sobrecarregá-lo.");
		else
			Avisar(pl, "Enfrente Pui Pui sob gravidade de 10×. Use E para sair do duelo.");
	}

	private void VoltarDaNave422(ServerPlayer pl)
	{
		Vec2? ponto = pl.VoltaDaNave422;
		pl.VoltaDaNave422 = null;
		pl.Observador422 = false;
		if (ponto is not { } origem || !Arenas422.Eh(pl.Zone) || !_players.TryGetValue(pl.Id, out var corpo) || corpo != pl) return;
		LargarOInput(pl);
		MoveToZone(pl.Id, SpawnZone, MapaDaZonaOuCatalogo(SpawnZone)?.PontoLivrePerto(origem) ?? origem);
	}

	private void SairDoDuelo422(ServerPlayer pl)
	{
		if (Arenas422.Eh(pl.Zone)) Retirar422(pl);
	}

	private void Retirar422(ServerPlayer pl)
	{
		bool titular = DaVez422(pl);
		if (!_fila422.Remove(pl)) return;
		VoltarDaNave422(pl);
		if (!titular || _voltando422 || _fim422 != 0) return;
		if (_chefe422 is { } chefe) CancelarDreno422(chefe);
		if (_fila422.Count == 0)
		{
			_chefe422 = null;
			AbandonarDuelo422();
			return;
		}
		var proximo = _fila422[0];
		proximo.Observador422 = false;
		MoveToZone(proximo.Id, Arenas422.Zona(true), LugarDaLuta422(true, 0));
		proximo.Facing = Facing.West;
		Avisar(proximo, "É sua vez. Transforme-se e segure C para atrair Yakon. Durante a sucção, carregue Ki ou mude de forma para sobrecarregá-lo.");
	}

	// (2026-12-17, o pedido 422) Premios, reset e salto da saga liberam inclusive quem apenas assistiu.
	private void EncerrarDuelo422()
	{
		if (_voltando422) return;
		if (_fim422 > NowMs() && _chefe422?.Ficha.dead == true) return;
		_voltando422 = true;
		try
		{
			if (_chefe422 is { } chefe) CancelarDreno422(chefe);
			_chefe422 = null;
			_fim422 = 0;
			foreach (var p in _fila422) VoltarDaNave422(p);
			_fila422.Clear();
		}
		finally { _voltando422 = false; }
	}

	private void TickDuelo422()
	{
		if (_chefe422 is not { } chefe) return;
		if (_fim422 != 0)
		{
			if (NowMs() >= _fim422) EncerrarDuelo422();
			return;
		}
		if (chefe.Ficha.dead || chefe.Ficha.KO) return;
		if (!_players.ContainsKey(chefe.Id)) { EncerrarDuelo422(); return; }
		for (int i = _fila422.Count - 1; i >= 0; --i)
		{
			var pl = _fila422[i];
			if (!_players.ContainsKey(pl.Id) || !pl.Zone.Equals(chefe.Zone) || pl.Ficha.KO || pl.Ficha.dead) Retirar422(pl);
		}
	}
}
