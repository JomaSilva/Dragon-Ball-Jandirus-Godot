using System.Runtime.CompilerServices;
using Jandirus.Core.Combat;
using Jandirus.Core.World;

namespace Jandirus.Server;

public partial class GameServer
{
	// (2026-12-17, o pedido 421) Cada Yakon, inclusive o de um replay, tem seu proprio relogio.
	// Ele so gira. O aviso fixa um alvo e o dreno continua ate a fuga, a interrupcao ou a sobrecarga.
	private sealed class Dreno421
	{
		public long Inicio, Ultimo, Luz;
		public ServerPlayer? Alvo;
		public string Forma = "";
		public Jandirus.Core.Forms.FormaOozaru Oozaru;
		public bool Mudou, Drenando;
	}

	private readonly ConditionalWeakTable<ServerPlayer, Dreno421> _drenos421 = new();

	private bool AoAlcance421(ServerPlayer y, ServerPlayer a)
	{
		const int alcance = 6 * ZoneCollision.TileSize;
		return EhJogador(a) && _players.TryGetValue(a.Id, out var atual) && atual == a && y.Zone.Equals(a.Zone)
			&& (a.Pos - y.Pos).LengthSquared <= alcance * alcance && !a.Ficha.KO && !EhCadaver(a)
			&& !a.Combate.NaoSeFere && !TempoParadoPara(a) && LinhaDeVisaoLivre(y, a)
			&& (!Arenas422.Escura(y.Zone) || DaVez422(a));
	}

	private void LuzDoYakon421(ServerPlayer y, ServerPlayer a, string fase, long ms)
	{
		string id = $"yakon421:{fase}:{y.Id}:{a.Id}";
		foreach (var pl in ZoneList(y.Zone.Hash))
			if (pl.Peer != null && (pl.Pos - y.Pos).LengthSquared <= 1000 * 1000)
				MandarEfeito(pl, id, ms);
	}

	// (2026-12-17, o pedido 423) A aura da tecla C na forma e a isca. Soltar C nao desfaz a succao ja iniciada.
	private static bool AtraiYakon423(ServerPlayer a) => Transformado423(a) && a.Carregando && a.AuraDaCarga;
	private static bool Transformado423(ServerPlayer p) => !p.Forma.NaBase || p.Oozaru != Jandirus.Core.Forms.FormaOozaru.Nao;

	private void CancelarDreno422(ServerPlayer y)
	{
		if (_drenos421.TryGetValue(y, out var d) && d.Alvo is { } alvo)
			LuzDoYakon421(y, alvo, d.Drenando ? "dreno" : "aviso", 0);
		_drenos421.Remove(y);
	}

	private void TicarDreno421(ServerPlayer y, long agora)
	{
		LargarOInput(y);
		var d = _drenos421.GetOrCreateValue(y);
		bool parado = y.Combate.Carencia > 0 || y.Combate.Stun > 0 || y.Combate.NaoSeFere || y.Ficha.KO || EhCadaver(y);
		if (d.Alvo is { } alvo)
		{
			bool cena = NoMeioDaTransformacao(alvo);
			if (parado || !AoAlcance421(y, alvo) || (!cena && alvo.Combate.IntocavelPara(y.Combate)))
			{
				LuzDoYakon421(y, alvo, d.Drenando ? "dreno" : "aviso", 0);
				d.Alvo = null;
			}
			else
			{
				y.Facing = MoveRules.FacingFrom(alvo.Pos - y.Pos, y.Facing);
				// (2026-12-17, o pedido 421) A cena pode soltar C. Guardar a troca de forma durante o dreno,
				// sem cobrar Ki dos segundos de invulnerabilidade e sem usar o BP antigo quando a cena terminar.
				if (d.Drenando && Transformado423(alvo) && (alvo.Forma.Atual != d.Forma || alvo.Oozaru != d.Oozaru)) d.Mudou = true;
				d.Oozaru = alvo.Oozaru;
				d.Forma = alvo.Forma.Atual;
				long desde = Math.Max(d.Ultimo, d.Inicio + 1000);
				d.Ultimo = agora;
				if (cena || agora < d.Inicio + 1000) return;
				if (!d.Drenando || agora >= d.Luz)
				{
					d.Drenando = true;
					d.Luz = agora + 800;
					LuzDoYakon421(y, alvo, "dreno", 1250);
				}
				double dt = Math.Clamp((agora - desde) / 1000.0, 0, 0.25);
				if (SugarKi421(y, alvo, dt, d)) d.Alvo = null;
				return;
			}
		}
		if (parado) return;

		ServerPlayer? perto = null;
		double melhor = double.MaxValue;
		foreach (var a in ZoneList(y.Zone.Hash))
		{
			if (!EhJogador(a) || (Arenas422.Escura(y.Zone) && !AtraiYakon423(a))) continue;
			double distancia = (a.Pos - y.Pos).LengthSquared;
			if (distancia >= melhor || !AoAlcance421(y, a) || a.Combate.IntocavelPara(y.Combate)) continue;
			perto = a;
			melhor = distancia;
		}
		if (perto == null) return;
		y.Facing = MoveRules.FacingFrom(perto.Pos - y.Pos, y.Facing);
		d.Alvo = perto;
		d.Inicio = d.Ultimo = agora;
		d.Forma = perto.Forma.Atual;
		d.Oozaru = perto.Oozaru;
		d.Mudou = d.Drenando = false;
		LuzDoYakon421(y, perto, "aviso", 1000);
		Avisar(perto, "Yakon vai sugar seu Ki! Afaste-se mais de 6 blocos!");
	}

	private static (int Dano, int Segundos) Sobrecarga421(double bp, double yakon)
	{
		if (Finito(yakon) == 0 || Finito(bp) == 0) return (0, 0);
		if (bp > 6 * yakon) return (100, 0);
		if (bp >= 5 * yakon) return (50, 10);
		if (bp >= 2 * yakon) return (10, 3);
		return (0, 0);
	}

	private bool SugarKi421(ServerPlayer y, ServerPlayer a, double dt, Dreno421 d)
	{
		double ki = Math.Min(Finito(a.Ficha.Ki), Finito(a.Ficha.MaxKi) * 0.15 * dt);
		if (ki <= 0) return false;
		bool forcar = a.Carregando || (d.Mudou && Transformado423(a));
		d.Mudou = false;
		var (dano, segundos) = forcar ? Sobrecarga421(a.Ficha.expressedBP, y.Ficha.expressedBP) : (0, 0);
		a.Ficha.Ki -= ki;
		y.Ficha.Ki += Math.Min(ki, Math.Max(0, y.Ficha.MaxKi - y.Ficha.Ki));
		if (dano == 0) return false;
		// (2026-12-17, o pedido 421) O excesso queima o corpo todo. A queda segue o caminho da saga e do credito ao jogador.
		var c = y.Combate;
		y.UltimoAgressor = a.Id;
		y.RancorAte = NowMs() + 90_000;
		foreach (var parte in c.Corpo.Partes)
			if (!parte.Decepado) parte.Vida = Math.Max(0, parte.Vida - parte.VidaMax * (dano / 100.0));
		c.SincronizarVida();
		// (2026-12-17, o pedido 422) A ultima parcela tambem explode. Nao ha nocaute nem golpe final por outra via.
		bool explodiu = dano == 100 || y.Ficha.HP <= 0.0001 || c.Corpo.DeveMorrer();
		LuzDoYakon421(y, a, explodiu ? "explosao" : "excesso", 500);
		if (!explodiu) c.Stun = Math.Max(c.Stun, segundos);
		else if (c.Morrer(ignorarSeguro: true))
		{
			if (y == _chefe422) _fim422 = NowMs() + 600;
			AoPerderALuta(y, a, morreu: true);
		}
		return true;
	}
}
