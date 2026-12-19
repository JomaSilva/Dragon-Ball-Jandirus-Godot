using Jandirus.Core.Tech;
using Jandirus.Core.World;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 417) Cada piloto conhece os sistemas onde pisou. Nao basta haver um nome no livro publico.
	private sealed record RotaDaCarta417(Nave Nave, Vec2 Destino, long Expira)
	{
		public bool Ativa;
		public Vec2? Anterior;
	}
	private readonly Dictionary<int, RotaDaCarta417> _rotas417 = [];

	private static string Endereco417(SistemaId s) => $"{s.Sx}/{s.Sy}";
	private void RegistrarPouso417(ServerPlayer p)
	{
		if (p.Peer == null || !EhJogador(p)) return;
		if (!Alem.EhOAlem(p.Zone) || p.Ficha.dead) p.Viagens417.Visitante = false;
		if (!PlanetaParaVoltar417(p.Zone) || ZonaMorta(p.Zone)) return;
		if (PosicaoNaGalaxia(p.Zone, p.Pos) is { } pos)
			p.Viagens417.Sistemas.Add(Endereco417(SistemaId.De(pos)));
	}

	private static bool DestinoDoSistema417(SistemaSolar sistema, Vec2 pos)
	{
		if ((sistema.PortoDeEntrada - pos).Length <= 2) return true;
		for (int k = 0; k < sistema.Orbitas; k++)
			if (sistema.NaCarta(k) && (sistema.Planeta(k).Pos - pos).Length <= 2) return true;
		return false;
	}

	private static bool ComCartaEVisita417(ServerPlayer p, Vec2 alvo) => TemNavSystem(p) && float.IsFinite(alvo.X) && float.IsFinite(alvo.Y)
		&& p.Viagens417.Sistemas.Contains(Endereco417(SistemaId.De(alvo)));

	private bool RotaVisitada417(ServerPlayer p, Vec2 alvo)
	{
		if (!ComCartaEVisita417(p, alvo)) return false;
		return Sistemas.Em(SeedDoUniverso, alvo) is { } s && DestinoDoSistema417(s, alvo);
	}

	private static float VelocidadeDeRumo417(int velocidade, bool volta) => Naves.Fator(velocidade) * (volta ? 1.2f : 1f);
	private bool RumoAtivo417(ServerPlayer p, Nave n) => _rotas417.TryGetValue(p.Id, out var r) && r.Nave == n && r.Ativa && Espaco.EhEspaco(p.Zone);

	private void RumoDaCarta417(ServerPlayer p, string arg)
	{
		if (NaveDoPiloto(p) is not { } n || p.Ficha.dead || EmPane417(n)) return;
		var partes = arg.Split('/');
		if (partes.Length != 2 || !float.TryParse(partes[0], System.Globalization.CultureInfo.InvariantCulture, out float x)
			|| !float.TryParse(partes[1], System.Globalization.CultureInfo.InvariantCulture, out float y) || !RotaVisitada417(p, new Vec2(x, y)))
		{
			if (_rotas417.Remove(p.Id)) { RecalcularVelocidade(p); MandarFicha(p); }
			return;
		}
		bool anterior = RumoAtivo417(p, n);
		_rotas417[p.Id] = new RotaDaCarta417(n, new Vec2(x, y), NowMs() + 86_400_000) { Ativa = anterior };
		Avisar(p, "Sistema já visitado. A nave ganha 20% de velocidade na rota de retorno.");
	}

	private static bool NoCurso417(Vec2 movimento, Vec2 resto) => movimento.LengthSquared < .01f
		|| (movimento.Normalized() - resto.Normalized()).LengthSquared < .04f;

	private void AtualizarRumo417(ServerPlayer p, Nave n)
	{
		if (!_rotas417.TryGetValue(p.Id, out var r)) return;
		bool espaco = Espaco.EhEspaco(p.Zone);
		bool mesmo = n.Zona.Equals(p.Zone);
		var delta = p.Pos - new Vec2(n.X, n.Y);
		bool parado = !espaco && r.Ativa;
		bool cancelar = r.Nave != n || parado || EmPane417(n) || p.Ficha.dead || NowMs() >= r.Expira || !TemNavSystem(p)
			|| (espaco && mesmo && (!NoCurso417(delta, r.Destino - p.Pos) || (r.Destino - p.Pos).Length < 256));
		if (cancelar) _rotas417.Remove(p.Id);
		bool ligado = espaco && !cancelar;
		if (ligado == r.Ativa) return;
		r.Ativa = ligado;
		RecalcularVelocidade(p);
		MandarFicha(p);
	}

	// (2026-12-16, o pedido 417) A 48x o passo chega a 256 px e pode pular um disco de 220 px. Testa tambem o caminho entre as amostras.
	private static bool CruzaDisco417(Vec2 a, Vec2 b, Vec2 centro, float raio)
	{
		var ab = b - a;
		var ac = centro - a;
		float t = ab.LengthSquared > 0 ? Math.Clamp((ab.X * ac.X + ab.Y * ac.Y) / ab.LengthSquared, 0f, 1f) : 0;
		return (a + ab * t - centro).LengthSquared <= raio * raio;
	}

	private PlanetaNoEspaco? PousoDaRota417(ServerPlayer p)
	{
		var atual = Espaco.PlanetaSob(SeedDoUniverso, p.Pos);
		if (!_rotas417.TryGetValue(p.Id, out var r) || !r.Ativa || r.Nave.PilotoId != p.Id) return atual;
		var anterior = r.Anterior;
		r.Anterior = p.Pos;
		if (atual != null || anterior is not { } a || (p.Pos - a).Length > Combustivel.MaiorPassoQueConta || a.Equals(p.Pos)) return atual;
		foreach (var planeta in Espaco.PorPerto(SeedDoUniverso, ChunkId.De(p.Pos)))
			if (CruzaDisco417(a, p.Pos, planeta.Pos, planeta.Raio)) return planeta;
		return null;
	}
}
