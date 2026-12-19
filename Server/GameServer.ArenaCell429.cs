using Jandirus.Core.Npc;
using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-18, o pedido 429) Ponto preferido no gramado da Terra. Antes dos jogos ninguem reserva esse chao.
	// Se alguem ja mora ali, Cell escolhe outra clareira e o save guarda a origem real ate o wipe.
	private static readonly int ClareiraPreferida429 = ArenaCell429.Chave(314, 306);
	private double _novaBuscaCell429;

	private int BuscarClareira429(int anterior = 0)
	{
		const int lado = ArenaCell429.Lado;
		var terra = ArenaCell429.Terra;
		if (_catalogo?.Get(terra) is not { Mapa: { } mapa } e || mapa.Width != lado || mapa.Height != lado
			|| !Godot.FileAccess.FileExists(e.Pedacos) || PedacosDoMapa.Ler(Godot.FileAccess.GetFileAsBytes(e.Pedacos)) is not { } dados) return 0;

		// (2026-12-18, o pedido 441) Primeiro Grass e BigGrass. Aceitar grama com terra so na falta de gramado puro.
		// Nunca cobrir elementos construidos. No andar de objetos so a vegetacao conhecida pode dar lugar ao piso.
		var mista = new bool[lado, lado];
		var arvore = new bool[lado, lado];
		var grama = new bool[lado, lado];
		for (int camada = 0; camada < dados.Camadas.Length; camada++)
			for (int cy = dados.Cy0; cy < dados.Cy1; cy++)
				for (int cx = dados.Cx0; cx < dados.Cx1; cx++)
				{
					if (!dados.Achar(cx, cy, camada, out int inicio, out int total)) continue;
					for (int i = 0; i < total; i++)
					{
						var c = dados.Celula(inicio, i);
						if ((uint)c.X >= lado || (uint)c.Y >= lado) continue;
						if (camada == 0)
						{
							grama[c.Y, c.X] = c.Fonte is 10 or 22 or 14;
							mista[c.Y, c.X] = c.Fonte == 14;
						}
						else if (c.Fonte is 19 or 21) arvore[c.Y, c.X] = true;
						else if (c.Fonte != 133) grama[c.Y, c.X] = false;
					}
				}
		void Ocupar(int x, int y)
		{
			if ((uint)x < lado && (uint)y < lado) grama[y, x] = false;
		}
		foreach (var bairro in Bairros.De("Earth"))
			foreach (var c in bairro.Celulas()) Ocupar(c.X, c.Y);
		foreach (var o in _noChao)
			if (o.Zona.Equals(terra))
			{
				var (x, y) = CatalogoDeObras.Celula(o.X, o.Y);
				Ocupar(x, y);
			}
		foreach (var nave in NavesParadasEm(terra))
		{
			var (x, y) = CatalogoDeObras.Celula(nave.X, nave.Y);
			Ocupar(x, y);
		}
		if (_bases.TryGetValue(terra.Hash, out var b))
			foreach (var caixa in VilaoAvulso.CaixasDasBases(b.Celulas.Keys))
				for (int y = Math.Max(0, caixa.Y0); y <= Math.Min(lado - 1, caixa.Y1); y++)
					for (int x = Math.Max(0, caixa.X0); x <= Math.Min(lado - 1, caixa.X1); x++) grama[y, x] = false;

		// Contagem acumulada para procurar um retangulo em tempo constante, mesmo num servidor cheio de bases.
		var livres = new int[lado + 1, lado + 1];
		var puras = new int[lado + 1, lado + 1];
		for (int y = 0; y < lado; y++)
		{
			int linha = 0, limpas = 0;
			for (int x = 0; x < lado; x++)
			{
				if (grama[y, x] && !mapa.Selada(x, y) && !mapa.NasceuDentro(x, y) && !mapa.Erguida(x, y) && !mapa.Coberta(x, y)
					&& !mapa.EhAgua(x, y) && !mapa.Indestrutivel(x, y) && !mapa.EhNuvem(x, y)
					&& (mapa.ServeDeChao(x, y) || arvore[y, x] || mapa.TemRocha(x, y) || mapa.Rebrotada(x, y))
					&& !NaZonaSeguraDoNascimento(terra, new Vec2(x + .5f, y + .5f) * ZoneCollision.TileSize))
				{
					linha++;
					if (!mista[y, x]) limpas++;
				}
				livres[y + 1, x + 1] = livres[y, x + 1] + linha;
				puras[y + 1, x + 1] = puras[y, x + 1] + limpas;
			}
		}
		int primeira = MelhorClareira429(puras, anterior);
		return primeira != 0 ? primeira : MelhorClareira429(livres, anterior);
	}

	private static int MelhorClareira429(int[,] livres, int anterior = 0)
	{
		// (2026-12-18, o pedido 441) Num save pequeno preservar o centro anterior, ou o ponto livre mais perto.
		// Na primeira construcao priorizar espaco para o publico. A margem nao e reservada.
		const int lado = ArenaCell429.Lado;
		int alvo = anterior > 0 ? anterior : ClareiraPreferida429;
		int idealX = alvo % lado - (anterior > 0 ? (ArenaCell429.Largura - 11) / 2 : 0);
		int idealY = alvo / lado - (anterior > 0 ? (ArenaCell429.Altura - 12) / 2 : 0);
		for (int margem = anterior > 0 ? 0 : 3; margem >= 0; margem--)
		{
			int w = ArenaCell429.Largura + margem * 2, h = ArenaCell429.Altura + margem * 2;
			int melhor = 0, menor = int.MaxValue;
			for (int y = 1; y + h < ArenaCell429.Lado; y++)
				for (int x = 1; x + w < ArenaCell429.Lado; x++)
				{
					if (livres[y + h, x + w] - livres[y, x + w] - livres[y + h, x] + livres[y, x] != w * h) continue;
					int dx = x + margem - idealX, dy = y + margem - idealY;
					int d = dx * dx + dy * dy;
					if (d >= menor) continue;
					melhor = ArenaCell429.Chave(x + margem, y + margem);
					if (d == 0) return melhor;
					menor = d;
				}
			if (melhor != 0) return melhor;
		}
		return 0;
	}

	private void SincronizarArenaCell429()
	{
		_novaBuscaCell429 = 0;
		var terra = ArenaCell429.Terra;
		Arena? terreno = ArenaCell429.Terreno(_sagas.ClareiraDoCell429);
		if (MapaDaZonaOuCatalogo(terra) is { } mapa) mapa.TerrenoDoCell429 = terreno;
		if (terreno is { } area && _lenha.TryGetValue(terra.Hash, out var lenha))
		{
			foreach (var ponto in lenha.Rebrotas.Keys.Where(c => area.Contem(c.X, c.Y)).ToArray())
				TirarRebrota(lenha, ponto, viraToco: true, comPoeira: false);
			ZelarPelosTocos(lenha);
		}
		// (2026-12-18, o pedido 441) As rochas sorteadas nao sao obras. Reassentar as que estao no lote sem minerar a reserva.
		if (_rochas.TryGetValue(terra.Hash, out var campo))
		{
			if (campo.Mapa != null) campo.Mapa.TerrenoDoCell429 = terreno;
			if (terreno is { } lote)
				foreach (var (x, y) in campo.DePe.Where(c => lote.Contem(c.X, c.Y)).ToArray())
				{
					TirarRocha(campo, x, y);
					if (!NascerRocha(campo, anunciar: true)) campo.Credito++;
				}
		}
		var retrato = PacoteDeRetratoDeCenario(terra);
		foreach (ServerPlayer p in ZoneList(terra.Hash))
			p.Peer?.Send(retrato, Protocol.ChannelReliable, DeliveryMethod.ReliableOrdered);
	}

	private Arena? ConstruirArenaCell429()
	{
		if (ArenaCell429.Terreno(_sagas.ClareiraDoCell429) is { } feita) return ArenaCell429.Piso(feita);
		int chave = BuscarClareira429();
		if (ArenaCell429.Terreno(chave) is not { } terreno) return null;
		_sagas.ClareiraDoCell429 = chave;
		_sagas.ArenaAmpliada441 = true;
		SincronizarArenaCell429();
		return ArenaCell429.Piso(terreno);
	}

	// (2026-12-18, o pedido 429) Um save anterior precisa comprovar a luta ou a volta Super Perfeita.
	// A marca NoTorneio sozinha nao basta, pois tambem esta acesa durante os cinco dias de espera.
	private static bool JogosIniciados429(EstadoDasSagas estado) => estado.Do("cell") is { } saga && saga.Chefes.Any(c =>
		c.Molde == "cell" && (c.NoTorneio && c.Fase == FaseDoChefe.NoMundo || c.Degrau >= 3
			|| c.Degrau == 2 && c.Fase != FaseDoChefe.ACaminho && saga.Fase is FaseDaSaga.Vencida or FaseDaSaga.Consumada));

	private void RetomarArenaCell429()
	{
		// (2026-12-18, o pedido 441) As obras e as bases ja foram lidas. Migrar uma unica vez, inclusive apos a saga.
		if (!_sagas.ArenaAmpliada441 && _sagas.ClareiraDoCell429 > 0)
		{
			_sagas.ClareiraDoCell429 = BuscarClareira429(_sagas.ClareiraDoCell429);
			_sagas.ArenaAmpliada441 = _sagas.ClareiraDoCell429 > 0;
			SincronizarArenaCell429();
			if (_sagas.ArenaAmpliada441) SalvarSagas();
			return;
		}
		if (ArenaCell429.Terreno(_sagas.ClareiraDoCell429) == null && JogosIniciados429(_sagas))
		{
			if (ConstruirArenaCell429() != null) SalvarSagas();
		}
		else SincronizarArenaCell429();
	}
}
