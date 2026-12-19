using Jandirus.Core.Npc;
using Jandirus.Core.World;

namespace Jandirus.Server;

// (2026-12-18, o pedido 429) Visita extra depois da vitoria em Namek. Nao ocupa um elo nem altera os replays ou o marco do Cell.
public partial class GameServer
{
	private const string Namek429 = "freeza_namek", Extra429 = "mecha429", Mecha429 = "mecha_freeza", Cold429 = "king_cold";
	private const int DiasDoRetorno429 = 5;
	private readonly EloDaSaga _visita429 = new()
	{
		Id = Extra429,
		Planeta = "Earth",
		Chefes =
		[
			new ChefeDaSaga { Molde = Mecha429, AoLadoDaNave = true },
			new ChefeDaSaga { Molde = Cold429, AoLadoDaNave = true },
		],
	};

	// So a conclusao da luta arma o retorno. O pulo do admin, o replay e a destruicao de Namek nao passam aqui.
	private void MarcarRevanche429(EstadoDoElo namek)
	{
		if (namek is not { Fase: FaseDaSaga.Vencida, Condenado: false } || _sagas.Revanche429 != null
			|| namek.Chefes.Find(c => c.Molde == Namek429) is not { Fase: FaseDoChefe.Derrotado } chefe) return;
		double pleno = chefe.Bps.LastOrDefault();
		if (!(pleno > 0 && double.IsFinite(pleno))) return;

		EstadoDoChefe Extra(string molde, double bp) => new() { Molde = molde, DiasRestantes = DiasDoRetorno429, Bps = [bp] };
		_sagas.Revanche429 = new EstadoDoElo
		{
			Id = Extra429,
			Disparou = true,
			Fase = FaseDaSaga.Contando,
			Chefes = [Extra(Mecha429, pleno), Extra(Cold429, pleno * .95)],
		};
	}

	private void DiaDaRevanche429()
	{
		if (_sagas.Revanche429 is not { Fase: FaseDaSaga.Contando } visita) return;
		foreach (EstadoDoChefe c in visita.Chefes)
			if (c.DiasRestantes > 0) c.DiasRestantes--;
	}

	private void CancelarRevanche429()
	{
		if (_sagas.Revanche429 is { } visita)
			foreach (EstadoDoChefe c in visita.Chefes)
				if (_players.TryGetValue(c.Corpo, out var npc) && npc.Papel is { DaSaga: true } papel && papel.Molde.Id == c.Molde)
					RemoverNpc(npc);
		_sagas.Revanche429 = null;
		TirarANaveDoElo(_visita429);
	}

	private void TicarRevanche429()
	{
		if (_sagas.Revanche429 is not { } visita) return;
		if (_sagas.Do(Namek429) is not { Fase: FaseDaSaga.Vencida } || visita.Chefes.Count != 2)
		{
			CancelarRevanche429();
			SalvarSagas();
			return;
		}
		if (visita.Chefes.Exists(c => c.DiasRestantes > 0)) return;

		// Corpo nao e serializado. Na volta recriar somente os sobreviventes, com os pinos e o pouso que ficaram no save.
		foreach (EstadoDoChefe c in visita.Chefes)
			if (c.Fase == FaseDoChefe.NoMundo && c.Corpo != 0)
				MonitorarChefe(_visita429, visita, c);
		if (!visita.Chefes.Exists(c => c.Fase is FaseDoChefe.NoMundo or FaseDoChefe.ACaminho))
		{
			CancelarRevanche429();
			SalvarSagas();
			return;
		}

		var terra = ZoneKey.Premade(_visita429.Planeta);
		if (ZonaCondenada(terra))
		{
			if (ZonaMorta(terra)) TirarANaveDoElo(_visita429);
			return;
		}
		if (NaveDoEloNoMundo(_visita429) == null)
		{
			_visita429.Nave = Array.Find(_cadeia, e => e.Id == Namek429)?.Nave;
			if (_visita429.Nave == null || _obras == null || _catalogo?.Get(terra) == null) return;
			if (!visita.TemNave && !SortearOLugarDaNave(_visita429, visita)) return;
			if (visita.Fase == FaseDaSaga.EmCurso) PorANaveDoElo(_visita429, visita);
		}
		bool mudou = false;
		foreach (EstadoDoChefe c in visita.Chefes)
		{
			if (c.Fase == FaseDoChefe.ACaminho || c.Fase == FaseDoChefe.NoMundo && c.Corpo == 0)
			{
				NascerChefeDaSaga(_visita429, visita, c);
				mudou = true;
			}
		}
		if (mudou) SalvarSagas();
	}
}
