using Jandirus.Core.World;

namespace Jandirus.Server;

/// <summary>
/// O PALCO DA `--diaglava` (ver `Client/RoboDaLava.cs`, o pedido 273, 2026-11-30): a meia-noite do LUGAR. Nenhuma regra mora aqui.
///
/// O `--horateste` e o `CeuDaTerraDeTeste` cravam a hora da TERRA, e cada mundo anda no relogio dele (o gerado tem rotacao e defasagem
/// da seed: `Ceu.DaSeed`). O meio-dia do lugar ja tinha porta (`CravarMeioDiaDaVariedade`, a conta do verb `admin_meio_dia`); a
/// meia-noite nao tinha, e a lava acesa so se prova de noite.
/// </summary>
public partial class GameServer
{
	/// <summary>
	/// A PROXIMA MEIA-NOITE DO LUGAR EM QUE O CORPO ESTA, de ceu limpo: o relogio do mundo anda pra frente ate la (a conta do
	/// `AdminMeioDia`, com a meia-noite no lugar do meio-dia) e o clima e o dos dois passos do `CravarMeioDiaDaVariedade` -- o `Limpo` de
	/// prazo zero derruba o que estiver forcado, e o segundo segura o ceu aberto pela hora que a bancada dura. A lua fica a que for: o luar
	/// clareia o chao e nunca a lava, e a regua do cinza tem folga pra lua cheia.
	/// </summary>
	internal void CravarMeiaNoiteDaLava(int id)
	{
		if (!_players.TryGetValue(id, out ServerPlayer? pl)) return;
		RelogioDoPlaneta relogio = RelogioDoLugar(pl);
		double dia = relogio.DiaLocal(TempoDoMundo);
		double alvo = Math.Floor(dia) + Ceu.MeiaNoite;
		if (alvo <= dia) alvo += 1;
		_adiantoDoCeu += (alvo - dia) * relogio.SegundosPorDia;

		ForcarClima(pl.Zone, TipoDeClima.Limpo, 0);
		ForcarClima(pl.Zone, TipoDeClima.Limpo, 3600, 0.02, "bancada");
		foreach (ServerPlayer o in _players.Values) MandarCeu(o);
	}

	/// <summary>
	/// A CELULA TAPA A VISAO no mapa pre-feito (o plano `.vis`: o que projeta a sombra do `Visao` do cliente)? Pro robo escolher um posto
	/// aberto na beira da lava -- pedra que so barra o passo nao escurece nada.
	/// </summary>
	internal bool CelulaOpacaNaFotoDaLava(string zona, int cx, int cy) => _catalogo?.Get(zona)?.Vista is { } vista && vista.BlockedCell(cx, cy);
}
