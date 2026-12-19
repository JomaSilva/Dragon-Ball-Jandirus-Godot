#if DEBUG
using Jandirus.Core.Tech;
using Jandirus.Core.World;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 417) A nave desta bancada nasce vazia e pertence a conta local. Nao compra nem consome nada da mochila.
	internal (Action<string> Exibir, Action Limpar) MontarCapital417(int id)
	{
		var p = _players[id];
		var (terra, volta) = (p.Zone, p.Pos);
		if (!Godot.OS.GetCmdlineArgs().Contains("--painel412teste") || terra.Name != "Earth" || p.Peer == null || _reparos417.ContainsKey(id))
			throw new InvalidOperationException("Palco da Capital indisponivel");
		var (voo, altura, med, bilhete) = (p.Voando, p.Altitude, p.Ficha.med, p.Viagens417.Visitante);
		const int t = ZoneCollision.TileSize;
		var nave = new Nave
		{
			Id = _proximaNaveId++, Tipo = NaveGrande.Tipo, ErguidaEm = NowMs(), DonoConta = p.Conta, DonoNome = p.Name, Senha = "417",
			ArmaduraMax = Math.Max(1, NaveGrande.ArmaduraMaxima(p.Ficha.expressedBP))
		};
		nave.Armadura = nave.ArmaduraMax;
		nave.PorZona(terra);
		var dentro = NaveGrande.ZonaDoInterior(nave.Id);
		var maquinas = new List<Obra>();
		void Maquina(string tipo, int lado)
		{
			var ch = NaveGrande.CelDaChegada;
			var lugar = NaveGrande.PixelDe((ch.X + lado, ch.Y));
			var o = new Obra
			{
				Id = _proximaObraId++, Tipo = tipo, X = lugar.X, Y = lugar.Y, DonoConta = p.Conta, DonoNome = p.Name, ErguidaEm = NowMs(),
				Aparafusada = true
			};
			o.PorZona(dentro);
			maquinas.Add(o);
			_noChao.Add(o);
		}
		Sala417? gravida = null;
		double maestria = p.Ficha.GravMastered;
		void Exibir(string qual)
		{
			switch (qual)
			{
				case "baba":
				case "kai":
				{
					var z = qual == "baba" ? terra : ZoneKey.Premade(Alem.ZonaDoCeu);
					if (!p.Zone.Equals(z)) MoveToZone(id, z, PontoDeNascimento(z));
					if (GuiaPerto417(p) is not { } guia || MapaDaZonaOuCatalogo(z) is not { } mapa)
						throw new InvalidOperationException("Guia indisponivel " + qual);
					var perto = mapa.PontoLivrePerto(guia.Pos + new Vec2(-t, 0));
					MoveToZone(id, z, perto);
					ApontarODivinoPerto();
					Vestir412(NowMs());
					break;
				}
				case "fora":
				{
					var origem = PontoDeNascimento(terra);
					var lugar = MapaDaZonaOuCatalogo(terra)?.PontoLivrePerto(origem + new Vec2(-6 * t, 0)) ?? origem;
					nave.X = lugar.X + t * 1.8f;
					nave.Y = lugar.Y;
					_naves.Add(nave);
					MoveToZone(id, terra, lugar);
					MandarObras(terra);
					Vestir412(NowMs());
					break;
				}
				case "dentro":
					Maquina("Gravity", -2);
					Maquina("Research_Station", 2);
					MoveToZone(id, dentro, NaveGrande.PixelDe(NaveGrande.CelDaChegada));
					MandarObras(dentro);
					break;
				case "robos420":
				{
					// (2026-12-17, o pedido 420) A Capital da bancada conserva os caminhos de entrada e da ponte.
					var c = CentroDaCamara420;
					var s = gravida = new Sala417 { X = c.X, Y = c.Y, Zona = dentro.Hash, Grau = 2, Funcao = 2 };
					ViajanteDe412(p);
					nave.Camara420 = s;
					p.Ficha.GravMastered = 500;
					MoveToZone(id, dentro, NaveGrande.PixelDe((c.X, c.Y + 1)));
					LigarSalaDeFoto420(p, s, 500, 500);
					Vestir412(NowMs());
					break;
				}
				case "desligar420":
					if (gravida != null)
					{
						DesligarSala420(gravida);
						nave.Camara420 = null;
						p.Ficha.GravMastered = maestria;
						gravida = null;
					}
					break;
				case "pane":
					PararCasco417(nave);
					MoveToZone(id, dentro, NaveGrande.PixelDe((NaveGrande.CelDoConsole.X, NaveGrande.CelDoConsole.Y + 1)));
					MandarObras(dentro);
					Vestir412(NowMs());
					break;
			}
		}
		void Limpar()
		{
			Exibir("desligar420");
			_reparos417.Remove(id);
			_paineis412.Remove(id);
			MoveToZone(id, terra, volta);
			(p.Voando, p.Altitude, p.Ficha.med, p.Viagens417.Visitante) = (voo, altura, med, bilhete);
			foreach (var o in maquinas) _noChao.Remove(o);
			_naves.Remove(nave);
			GravarMundo();
			GravarNaves();
			MandarObras(terra);
			MandarFicha(p);
			ApontarODivinoPerto();
			Vestir412(NowMs());
		}
		return (Exibir, Limpar);
	}
}
#endif
