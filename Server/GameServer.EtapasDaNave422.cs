using Jandirus.Core.Npc;
using Jandirus.Core.World;

namespace Jandirus.Server;

public partial class GameServer
{
	// (2026-12-17, o pedido 422) A etapa e o primeiro chefe ainda pendente do elo. O estado,
	// o premio e o BP pinado continuam os mesmos da saga, inclusive depois de um reinicio.
	private const string PortaDoBabidi422 = "A nave do Babidi está aberta! Aproxime-se e use Entrar para enfrentar Pui Pui.";
	private static bool PelaNave422(EloDaSaga elo, EstadoDoChefe c) => elo.Id == "boo" && c.Molde is "pui_pui" or "yakon" or "dabura";

	private static EstadoDoChefe? PrimeiroDaNave422(EstadoDoElo est) =>
		est.Chefes.Find(c => (c.Molde is "pui_pui" or "yakon" or "dabura") && (c.Fase is FaseDoChefe.NoMundo or FaseDoChefe.ACaminho));

	// O setimo dia abre a porta. O chamado de hoje inclui o salto do admin e a restauracao da Terra.
	private void AbrirANave422(EloDaSaga elo, EstadoDoElo est)
	{
		if (elo.Id != "boo" || !est.Disparou || PrimeiroDaNave422(est) is not { Fase: FaseDoChefe.ACaminho, DiasRestantes: <= 0 } c
			|| SagaEsperaOPlaneta(elo, c)) return;
		if (NaveDoEloNoMundo(elo) == null)
		{
			if (!est.TemNave && !SortearOLugarDaNave(elo, est)) return;
			PorANaveDoElo(elo, est);
			if (NaveDoEloNoMundo(elo) == null) return;
		}
		if (est.Fase != FaseDaSaga.Contando) return;
		est.Fase = FaseDaSaga.EmCurso;
		if (c.Molde == "pui_pui") AnunciarNoMundo(PortaDoBabidi422);
		SalvarSagas();
	}

	private string EtapaDaNave422()
	{
		if (_sagas.Do("boo") is not { Disparou: true, TemNave: true, Fase: FaseDaSaga.EmCurso } est
			|| PrimeiroDaNave422(est) is not { } c || c.DiasRestantes > 0
			|| Array.Find(_cadeia, e => e.Id == "boo") is not { } elo || NaveDoEloNoMundo(elo) == null
			|| ZonaCondenada(ZoneKey.Premade(elo.Planeta))) return "";
		if (c.Fase == FaseDoChefe.NoMundo && (c.Molde == "dabura" || ChefeNaArena422(c) is not { } chefe || VenceuODuelo422(chefe))) return "";
		return c.Molde;
	}

	private ServerPlayer? ChefeNaArena422(EstadoDoChefe c) =>
		_players.TryGetValue(c.Corpo, out var npc) && npc.Papel is { DaSaga: true } papel && papel.Molde.Id == c.Molde
		&& npc.Zone.Equals(Arenas422.Zona(c.Molde == "yakon")) ? npc : null;

	private ServerPlayer? ChamarChefe422(string molde)
	{
		if (string.IsNullOrEmpty(molde) || EtapaDaNave422() != molde || _sagas.Do("boo") is not { } est
			|| Array.Find(_cadeia, e => e.Id == "boo") is not { } elo || PrimeiroDaNave422(est) is not { } c) return null;
		if (c.Fase == FaseDoChefe.NoMundo) return ChefeNaArena422(c);
		NascerChefeDaSaga(elo, est, c, ComoChegou.PelaNave422);
		if (c.Fase != FaseDoChefe.NoMundo) return null;
		SalvarSagas();
		return _players.GetValueOrDefault(c.Corpo);
	}

	private static void EsperarNaNave422(EstadoDoChefe c)
	{
		c.Fase = FaseDoChefe.ACaminho;
		c.DiasRestantes = c.Corpo = 0;
		c.Engajou = c.Carregando = c.ChegadaArmada = false;
		c.ChegaEm = c.UltimatoEm = 0;
	}

	// So o Pui Pui pode perder por nocaute. Yakon precisa da morte por sobrecarga.
	private static bool VenceuODuelo422(ServerPlayer chefe) =>
		chefe.Ficha.dead || chefe.Ficha.KO && chefe.Papel?.Molde.Id == "pui_pui" && Arenas422.Eh(chefe.Zone);

	private void VitoriaDoDuelo422(EloDaSaga elo, EstadoDoElo est, EstadoDoChefe c, ServerPlayer chefe)
	{
		MorreuOChefe(elo, est, c, chefe);
		if (!chefe.Ficha.dead) RemoverNpc(chefe);
	}

	// Chamado na saida do ultimo participante. O chefe derrotado entre dois tiques ja rendeu a vitoria.
	private void AbandonarDuelo422()
	{
		if (_sagas.Do("boo") is not { Fase: FaseDaSaga.EmCurso } est
			|| PrimeiroDaNave422(est) is not { Fase: FaseDoChefe.NoMundo, Molde: "pui_pui" or "yakon" } c
			|| Array.Find(_cadeia, e => e.Id == "boo") is not { } elo) return;
		ServerPlayer? chefe = ChefeNaArena422(c);
		if (chefe != null && VenceuODuelo422(chefe)) { VitoriaDoDuelo422(elo, est, c, chefe); return; }
		EsperarNaNave422(c);
		if (chefe != null) RemoverNpc(chefe);
		SalvarSagas();
	}

	// Quem estava na arena torna a esperar na porta. Num save antigo o Dabura podia estar na Terra
	// apenas observando. Se ja lutava, continua de onde parou, como o Boo e os demais chefes.
	private void RetomarANave422()
	{
		if (_sagas.Do("boo") is not { Disparou: true, Fase: FaseDaSaga.EmCurso } est) return;
		bool mudou = false;
		bool pendente = est.Chefes.Exists(c => (c.Molde is "pui_pui" or "yakon") && (c.Fase is FaseDoChefe.NoMundo or FaseDoChefe.ACaminho));
		foreach (var c in est.Chefes)
		{
			if (c.Fase != FaseDoChefe.NoMundo) continue;
			if (c.Molde is "pui_pui" or "yakon" || c.Molde == "dabura" && (pendente || ZonaCondenada(ZoneKey.Premade("Earth"))))
			{
				EsperarNaNave422(c);
				mudou = true;
			}
		}
		if (mudou) SalvarSagas();
	}
}
