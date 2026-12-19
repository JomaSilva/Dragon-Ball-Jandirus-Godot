using Jandirus.Core.Combat;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public partial class GameServer
{
	// (2026-12-17, o pedido 422) O E chega pelo funil dos verbos. So o relogio, o segundo jogador e as quedas sao de palco.
	private void ProvarDuelo422(ServerPlayer pl)
	{
		const int t = ZoneCollision.TileSize;
		const string entrar = Interacoes.VerboDaNave422, sair = Interacoes.VerboDaSaida422;
		void Entrar(ServerPlayer p) => Verbo(p, entrar, "");
		void Sair(ServerPlayer p) => Verbo(p, sair, "");
		bool EmTerra(ServerPlayer p) => p.Zone.Equals(SpawnZone) && !p.Observador422 && p.VoltaDaNave422 == null && !_fila422.Contains(p);
		bool SoUm(ServerPlayer p) => _fila422.Count == 1 && DaVez422(p) && !p.Observador422;
		var forjados = new List<ServerPlayer>();
		var antes = (pl.Zone, pl.Pos, pl.Moving, pl.Facing, pl.Ficha.GravMastered, pl.Ficha.BP, pl.Karma, pl.Combate.Carencia);
		double ceu = _adiantoDoCeu;
		try
		{
			ZerarBab();
			var elo = Array.Find(_cadeia, e => e.Id == EloDaBancadaBabidi)!;
			var est = Elo(elo.Id);
			pl.Ficha.GravMastered = 10;
			pl.Combate.Carencia = 0;
			DispararElo(elo, est, pl);
			if (NaveDoEloNoMundo(elo) is not { } nave)
			{
				AfirmarBab("D422.1. A nave existe no aviso", false);
				return;
			}
			var perto = new Vec2(nave.X, nave.Y + t);
			PorOJogadorBab(pl, perto);
			AfirmarBab("D422.1. A nave oferece so Entrar. A arena oferece so Sair",
				Interacoes.De(nave.Tipo) is [{ Rotulo: "Entrar", Verbo: entrar, Forma: Interacoes.Forma.Direta }]
				&& Interacoes.De(Interacoes.TipoDaSaida422) is [{ Rotulo: "Sair", Verbo: sair, Forma: Interacoes.Forma.Direta }]
				&& !Interacoes.Aceita(nave.Tipo, sair) && ReferenceEquals(ObraQueAceita(pl, entrar), nave));

			for (int i = 0; i < 6; ++i) AvancarUmDia();
			var fechado = Ouvir(() => Entrar(pl));
			AfirmarBab("D422.2. No sexto dia a nave ainda recusa o clique junto a porta",
				EmTerra(pl) && Disse(fechado, "ainda está fechada") && ChefeBab("pui_pui") is { DiasRestantes: 1, Fase: FaseDoChefe.ACaminho });
			AvancarUmDia();
			PorOJogadorBab(pl, new Vec2(nave.X, nave.Y + Interacoes.Alcance + 1));
			var longe = Ouvir(() => Entrar(pl));
			bool recusou = EmTerra(pl) && Disse(longe, "Aproxime-se") && EtapaDaNave422() == "pui_pui";
			PorOJogadorBab(pl, perto);
			Verbo(pl, entrar, "yakon");
			Sair(pl);
			AfirmarBab("D422.3. Nem de longe, nem escolhendo um chefe por argumento. Sair na Terra nao altera a etapa",
				recusou && EmTerra(pl) && _chefe422 == null && _fila422.Count == 0 && EtapaDaNave422() == "pui_pui");

			// O segundo corpo usa o canal do cliente da bancada sem ocupar outra vaga de login e sem desconectar o primeiro.
			var outro = GcForjar("Plateia 422", SpawnZone, perto, forjados);
			outro.Peer = pl.Peer;
			outro.Combate.Carencia = 0;
			Entrar(pl);
			var primeiro = _chefe422;
			Entrar(outro);
			AfirmarBab("D422.4. So um entra no planeta de Pui Pui e a gravidade e 10x",
				SoUm(pl) && primeiro?.Papel?.Molde.Id == "pui_pui" && pl.Zone.Equals(Arenas422.Zona(false))
				&& Esmagamento.Gravidade(pl.Ficha) == 10 && EmTerra(outro));
			Sair(pl);
			bool reiniciou = EmTerra(pl) && _fila422.Count == 0 && _chefe422 == null && EtapaDaNave422() == "pui_pui"
				&& primeiro != null && !_players.ContainsKey(primeiro.Id);
			Entrar(pl);
			var pui = _chefe422;
			AfirmarBab("D422.5. Abandonar nao vence Pui Pui. Reentrar abre a mesma etapa com chefe novo",
				reiniciou && pui != null && pui != primeiro && SoUm(pl) && pui.Papel?.Molde.Id == "pui_pui");
			if (pui == null) return;
			DerrubarSy(pui, pl);
			AfirmarBab("D422.6. A vitoria devolve o lutador a Terra. Yakon aguarda nova entrada",
				EmTerra(pl) && ChefeBab("pui_pui") is { Fase: FaseDoChefe.Derrotado } && EtapaDaNave422() == "yakon" && _chefe422 == null);

			bool ouvia = Ouvir(() => Verbo(outro, "quem", "")).Count > 0;
			Entrar(pl);
			Entrar(outro);
			var yakon = _chefe422;
			AfirmarBab("D422.7. No planeta escuro a ordem de entrada separa lutador e espectador",
				yakon?.Papel?.Molde.Id == "yakon" && _fila422.Count == 2 && DaVez422(pl) && !pl.Observador422
				&& Assiste422(outro) && pl.Zone.Equals(outro.Zone) && !pl.Pos.Equals(outro.Pos));
			if (yakon == null) return;
			outro.Combate.Carencia = 0;
			bool imune = outro.Combate.Blindado && outro.Combate.Corpo.Achar(Body.NomeDoTronco) is { } tronco
				&& !outro.Combate.Ferir(tronco, 10, letal: false, doMundo: true);
			AfirmarBab("D422.8. Sem carencia, a plateia continua protegida. Nao comanda golpes, tecnicas ou transformacoes",
				imune && RecusaPlateia422(outro, Protocol.C2S.Action) && RecusaPlateia422(outro, Protocol.C2S.Habilidade)
				&& RecusaPlateia422(outro, Protocol.C2S.Transformar) && !RecusaPlateia422(outro, Protocol.C2S.Chat)
				&& ouvia && Ouvir(() => Verbo(outro, "quem", "")).Count == 0);
			Sair(outro);
			bool saiuDaPlateia = EmTerra(outro) && SoUm(pl) && _chefe422 == yakon;
			Entrar(outro);
			bool voltou = Assiste422(outro);
			Sair(pl);
			outro.Combate.Carencia = 0;
			AfirmarBab("D422.9. Espectador pode sair. Se o titular desiste, o proximo assume a mesma luta sem o escudo",
				saiuDaPlateia && voltou && EmTerra(pl) && SoUm(outro) && _chefe422 == yakon && outro.Pos.Equals(LugarDaLuta422(true, 0))
				&& !outro.Combate.Blindado && !RecusaPlateia422(outro, Protocol.C2S.Action));

			Entrar(pl);
			bool assistiu = Assiste422(pl);
			outro.Ficha.KO = true;
			TickDuelo422();
			outro.Ficha.KO = false;
			AfirmarBab("D422.10. O nocaute do titular tambem entrega a vez ao proximo",
				assistiu && EmTerra(outro) && SoUm(pl) && _chefe422 == yakon && pl.Pos.Equals(LugarDaLuta422(true, 0)));
			Entrar(outro);
			bool haviaPlateia = Assiste422(outro);
			DerrubarYakon422(yakon, pl);
			AfirmarBab("D422.11. A queda do Yakon devolve tambem a plateia. Dabura ainda nao chegou",
				haviaPlateia && EmTerra(pl) && EmTerra(outro) && _fila422.Count == 0 && EtapaDaNave422() == "dabura"
				&& ChefeBab("dabura") is { Fase: FaseDoChefe.ACaminho });
			Entrar(pl);
			AfirmarBab("D422.12. Outra entrada chama Dabura na Terra sem levar ninguem para a arena",
				EmTerra(pl) && EmTerra(outro) && _fila422.Count == 0 && ChefeBab("dabura") is { Fase: FaseDoChefe.NoMundo } c
				&& Corpo(c) is { } dabura && dabura.Zone.Equals(SpawnZone));
		}
		finally
		{
			foreach (var outro in forjados) outro.Peer = null;
			try
			{
				_fim422 = 0;
				EncerrarDuelo422();
			}
			finally
			{
				foreach (var outro in forjados) GcRecolher(outro);
				_adiantoDoCeu = ceu;
				ZerarBab();
				if (!pl.Zone.Equals(antes.Zone)) MoveToZone(pl.Id, antes.Zone, antes.Pos);
				(pl.Pos, pl.Moving, pl.Facing, pl.Ficha.GravMastered) = (antes.Pos, antes.Moving, antes.Facing, antes.GravMastered);
				(pl.Ficha.BP, pl.Karma, pl.Combate.Carencia) = (antes.BP, antes.Karma, antes.Carencia);
			}
		}
	}
}
