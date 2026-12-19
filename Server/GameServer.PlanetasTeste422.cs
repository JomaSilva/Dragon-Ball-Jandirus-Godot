using Jandirus.Core.Stats;
using Jandirus.Core.World;

namespace Jandirus.Server;

public partial class GameServer
{
	// (2026-12-17, o pedido 422) As mesmas plantas que o cliente recebe, comparadas com a colisao e o peso sentidos no servidor.
	private void ProvarPlanetas422(ServerPlayer pl)
	{
		ZoneKey pui = Arenas422.Zona(false), yakon = Arenas422.Zona(true), terra = ZoneKey.Premade("Earth");
		bool Livre(bool escuro)
		{
			ZoneKey z = Arenas422.Zona(escuro);
			var planta = Arenas422.Planta(z);
			Vec2 centro = Arenas422.Centro(escuro);
			var mapa = MapaDaZonaOuCatalogo(z);
			var vista = MapaDaVista(z);
			if (mapa == null || vista == null || !mapa.SaiuDe(planta.Colisao) || !vista.SaiuDe(planta.QueEsconde)
				|| !mapa.BlockedCell(0, 0) || !vista.BlockedCell(0, 0) || !mapa.Indestrutivel(0, 0)) return false;
			const int t = ZoneCollision.TileSize;
			for (int y = -7; y <= 7; y++)
			for (int x = -7; x <= 7; x++)
			{
				Vec2 ponto = centro + new Vec2(x * t, y * t);
				if (MoveRules.Occupied(mapa, ponto) || vista.BlockedAt(ponto)) return false;
			}
			return planta.Cidade == null && planta.PortaDaSala == null;
		}

		AfirmarBab("P422.1. As duas arenas sao interiores distintos, fora da navegacao e do teleporte",
			Arenas422.Eh(pui) && Arenas422.Eh(yakon) && !Arenas422.Eh(terra) && pui.Hash != yakon.Hash
			&& !Espaco.EhPlaneta(pui) && !Espaco.EhPlaneta(yakon) && ZonaFechadaAoTeleporte(pui) && ZonaFechadaAoTeleporte(yakon));
		AfirmarBab("P422.2. Deserto e planeta escuro tem chao, vista e sete celulas livres em cada direcao",
			!Arenas422.Escura(pui) && Arenas422.Escura(yakon) && Arenas422.Planta(pui).Bioma == BiomaDeTerreno.Deserto
			&& Arenas422.Planta(yakon).Bioma == BiomaDeTerreno.Morto && Livre(false) && Livre(true));

		// (2026-12-17, o pedido 422) A testemunha da gravidade muda de zona de verdade. Nenhuma escrita em disco ou na ficha do jogador.
		var forjados = new List<ServerPlayer>();
		try
		{
			Vec2 porta = pl.Zone.Equals(terra) ? pl.Pos : PontoDeNascimento(terra);
			var visita = GcForjar("Prova dos planetas", terra, porta, forjados);
			visita.Ficha.GravMastered = 1;
			visita.VoltaDaNave422 = porta;
			bool SalvouAPorta()
			{
				var save = AccountStore.DeJogador(visita, NowMs());
				return save.Zona == terra.Name && save.ZonaTipo == terra.Kind && save.ZonaSeed == terra.Seed && save.X == porta.X && save.Y == porta.Y;
			}

			MoveToZone(visita.Id, pui, Arenas422.Centro(false));
			bool guardou = SalvouAPorta();
			AfirmarBab("P422.3. Pui Pui pesa 10x sem conceder maestria e nao deixa viajar",
				visita.Zone.Equals(pui) && Esmagamento.Gravidade(visita.Ficha) == 10 && visita.Ficha.GravMastered == 1
				&& Esmagamento.Esmaga(visita.Ficha) && PorQueNaoSaiDaqui(visita).Length > 0, $"peso {Esmagamento.Gravidade(visita.Ficha)}");

			MoveToZone(visita.Id, yakon, Arenas422.Centro(true));
			AfirmarBab("P422.4. Yakon volta a 1x e nao deixa viajar",
				visita.Zone.Equals(yakon) && Esmagamento.Gravidade(visita.Ficha) == 1 && !Esmagamento.Esmaga(visita.Ficha)
				&& PorQueNaoSaiDaqui(visita).Length > 0, $"peso {Esmagamento.Gravidade(visita.Ficha)}");
			AfirmarBab("P422.5. O autosave nas duas lutas guarda a porta da nave na Terra", guardou && SalvouAPorta() && visita.Zone.Equals(yakon));

			var antigo = new ServerPlayer { Zone = yakon, Pos = Arenas422.Centro(true), Ficha = new Fighter() };
			OndeEsteCorpoPodeAcordar(antigo);
			AfirmarBab("P422.6. Um save antigo no escuro acorda na entrada da Terra", antigo.Zone.Equals(terra) && antigo.Pos.Equals(PontoDeNascimento(terra)));
		}
		finally
		{
			foreach (ServerPlayer visita in forjados) GcRecolher(visita);
		}
	}
}
