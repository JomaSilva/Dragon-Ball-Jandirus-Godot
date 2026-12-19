#if DEBUG
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 417) Usa a fabrica do Eco sem sortear contas, abrir evento ou dar tempo para a IA atacar o host.
	private ServerPlayer EcoDaFoto417(ServerPlayer p, Vec2 local, Vestes412 cena)
	{
		var z = p.Zone;
		var anterior = _m412.Frentes.GetValueOrDefault(z.Hash);
		var salvo = (_selecionadoEco412, _alterado412, _lugarDosViloes);
		var frente = new Frente412
		{
			Tipo = Evento412.Eco,
			Espelho = new ModeloEco412
			{
				Nome = p.Name, Raca = p.Race, Classe = p.Ficha.Class, Sangue = p.Ficha.SaiyanLineage,
				Genero = p.Genero, Visual = p.Visual.Copiar(), BP = p.Ficha.BP,
				MaestriaDivina = p.Ficha.godki?.mastery ?? 0, Maestrias = p.Forma.Maestria.ParaSave(),
				Liberadas = [.. p.Forma.Liberadas.Where(id => id != p.FormaEmprestadaPeloRitual)]
			}
		};
		try
		{
			_m412.Frentes[z.Hash] = frente;
			var eco = NascerEco412(z, local) ?? throw new InvalidOperationException("Eco ausente no palco");
			eco.Cerebro = null;
			eco.Papel!.DaSaga = false;
			cena.Pessoas.Add((eco.Id, 0, frente.Nome(), ""));
			return eco;
		}
		finally
		{
			(_selecionadoEco412, _alterado412, _lugarDosViloes) = salvo;
			if (anterior == null) _m412.Frentes.Remove(z.Hash);
			else _m412.Frentes[z.Hash] = anterior;
		}
	}

	// (2026-12-16, o pedido 417) Montagem temporaria. As tres funcoes da cidade usam o mesmo molde, cada uma com sua semente e nome.
	// (2026-12-17, o pedido 426) Somente o host local, na Terra. A foto da recusa nao compra nem reserva nada.
	internal void CreditoDeTeste426(int id)
	{
		var p = _players[id];
		if (!FotosLocais417(p)) throw new InvalidOperationException("Fora do palco local");
		p.Ficha.Zeni = 12000;
		MandarCarteira(p);
	}

	internal Action VisitarPraca426(int id, Godot.Vector2 ponto)
	{
		var p = _players[id];
		if (!FotosLocais417(p) || p.Zone.Name != "Earth") throw new InvalidOperationException("Fora do palco local");
		var praca = Pracas412.First(q => q.Zona.Equals(p.Zone) && q.Ponto().X == ponto.X && q.Ponto().Y == ponto.Y);
		var local = p.Pos;
		double saldo = p.Ficha.Zeni;
		p.Ficha.Zeni = 0;
		MoveToZone(id, p.Zone, praca.Ponto(0, 2));
		return () =>
		{
			p.Ficha.Zeni = saldo;
			MandarCarteira(p);
			MoveToZone(id, p.Zone, local);
		};
	}

	internal (int[] Ids, Vestes412 Cena, Action Voltar) FotoDaCidade417(int id, bool eco)
	{
		var p = _players[id];
		var zona = p.Zone;
		if (!FotosLocais417(p) || zona.Name != "Earth" || MapaDaZonaOuCatalogo(zona) is not { } mapa)
			throw new InvalidOperationException("O palco exige o host local da bancada na Terra");
		var origem = p.Pos;
		var cena = new Vestes412 { Zona = zona.Hash };
		var corpos = new List<ServerPlayer>();
		var praca = Pracas412.Where(q => q.Zona.Equals(zona)).MinBy(q => ZoneList(zona.Hash).Count(n => (n.Pos - q.Ponto()).Length < 240))
			?? throw new InvalidOperationException("Terra sem praca");
		void Ator(string nome, int x, int y)
		{
			string chave = "foto417:" + nome;
			Plantao412(chave, nome, praca, praca.Ponto(x, y));
			var npc = NoPosto412(chave) ?? throw new InvalidOperationException("Posto ausente " + nome);
			_postosCidade412.Remove(chave);
			npc.Cerebro = null;
			corpos.Add(npc);
		}
		void Voltar()
		{
			foreach (var n in corpos)
			{
				_duelosEco412.Remove(n);
				if (_players.GetValueOrDefault(n.Id) == n) RemoverNpc(n);
			}
			MoveToZone(id, zona, origem);
		}
		try
		{
			if (eco)
			{
				MoveToZone(id, zona, mapa.PontoLivrePerto(praca.Ponto(-10, 0)));
				corpos.Add(EcoDaFoto417(p, mapa.PontoLivrePerto(praca.Ponto(-7, 0)), cena));
			}
			else
			{
				MoveToZone(id, zona, mapa.PontoLivrePerto(praca.Ponto(0, 2)));
				Ator("Atendente 1", -3, -1);
				Ator("Pesquisador", 3, -1);
				Ator("Desaparecido", 0, -2);
				PontosCidade412(p, cena);
			}
			return (corpos.Select(n => n.Id).ToArray(), cena, Voltar);
		}
		catch
		{
			Voltar();
			throw;
		}
	}
}
#endif
