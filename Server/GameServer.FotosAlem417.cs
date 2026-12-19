#if DEBUG
namespace Jandirus.Server;

public partial class GameServer
{
	// (2026-12-16, o pedido 417) So no host de fotos. Usa o palco da v030, sem pagar, reviver ou salvar a viagem.
	internal Action FotoDoAlem417(int id, bool mente)
	{
		var p = _players[id];
		var (zona, pos, med) = (p.Zone, p.Pos, p.Ficha.med);
		var (morto, ko, karma) = (p.Ficha.dead, p.Ficha.KO, p.Karma);
		var (briga, luta) = (p.Combate.EmCombate, p.Combate.LutandoDeVerdade);
		var (viajou, hora, enma) = (p.MorteJaViajou, p.RelogioDaMorte, p.Alma417.EnmaEm);
		var (inferno, passe) = (p.Ficha.hell_lockout_until, p.Ficha.passe_do_enma_ate);
		if (mente) EntrarNaMenteDeTeste(id);
		else if (!PalcoV30_MortoAoLadoDoEnma(id, p.Ficha.Zeni)) throw new InvalidOperationException("Enma ausente no palco");
		return () =>
		{
			if (mente) SairDaMente(p, "");
			p.Ficha.med = med;
			(p.Ficha.dead, p.Ficha.KO, p.Karma) = (morto, ko, karma);
			(p.Combate.EmCombate, p.Combate.LutandoDeVerdade) = (briga, luta);
			(p.MorteJaViajou, p.RelogioDaMorte, p.Alma417.EnmaEm) = (viajou, hora, enma);
			(p.Ficha.hell_lockout_until, p.Ficha.passe_do_enma_ate) = (inferno, passe);
			if (!mente) MoveToZone(id, zona, pos);
			MandarFicha(p);
		};
	}
}
#endif
