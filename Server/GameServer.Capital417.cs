using Jandirus.Core.Tech;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 417) A chave continua com o proprietario. Entrar por uma brecha no casco nao entrega o leme.
	private static bool CapitalMinha417(ServerPlayer p, Nave n) => NaveGrande.EhNaveGrande(n.Tipo) && !string.IsNullOrEmpty(p.Conta)
		&& string.Equals(p.Conta, n.DonoConta, StringComparison.OrdinalIgnoreCase);

	private static bool CascoDanificado417(Nave n) => NaveGrande.EhNaveGrande(n.Tipo) && n.ArmaduraMax > 0 && n.Armadura < n.ArmaduraMax;
	private static bool EmPane417(Nave n) => CascoDanificado417(n) && n.Armadura <= 0;
	private static bool PedeCodigo417(Nave n, bool dono) => !dono && n.Senha.Length > 0 && !EmPane417(n);

	private static void Entrada417(Nave n, string pessoa, bool autorizado)
	{
		if (autorizado || !EmPane417(n)) n.Invasores417.Remove(pessoa);
		else n.Invasores417.Add(pessoa);
	}

	private bool RecusarPonte417(ServerPlayer p, Nave n)
	{
		if (EmPane417(n)) { Avisar(p, "Capital em pane. O proprietário precisa reparar o casco."); return true; }
		if (CapitalMinha417(p, n) || !n.Invasores417.Contains(p.Assinatura)) return false;
		Avisar(p, "Embarque novamente com autorização para operar a nave.");
		return true;
	}

	private static void PararCasco417(Nave n)
	{
		n.Armadura = 0;
		n.TemRumo = false;
		n.RumoPor = "";
		n.VoltaEm = n.LancaEm = 0;
	}

	private void DesativarCapital417(Nave n, ServerPlayer? autor)
	{
		PararCasco417(n);
		if (n.PilotoId != 0 && _players.TryGetValue(n.PilotoId, out var piloto))
		{
			_rotas417.Remove(piloto.Id);
			PararDePilotar(piloto, n, "O casco cedeu. Você voltou à ponte.");
		}
		n.PilotoId = 0;
		GravarNaves();
		MandarObras(n.Zona);
		foreach (var dentro in ZoneList(NaveGrande.ZonaDoInterior(n.Id).Hash))
			if (dentro.Peer != null) Avisar(dentro, "Capital em pane. A entrada está aberta até o reparo.");
		if (autor != null) Avisar(autor, "Você desativou a Capital. É possível embarcar sem senha.");
	}

	private Nave? AlvoDoReparo417(ServerPlayer p)
	{
		Nave? n = NaveDaPonteDe(p) ?? NavePerto(p);
		return n != null && NaveGrande.EhNaveGrande(n.Tipo) && n.ArmaduraMax > 0 && n.PilotoId == 0 && n.LancaEm == 0 && !n.TemRumo ? n : null;
	}

	private static bool PodeReparar417(ServerPlayer p, Nave n, Nave? perto, double inicial) =>
		n == perto && CapitalMinha417(p, n) && CascoDanificado417(n) && n.Armadura == inicial;

	// (2026-12-16, o pedido 417) O custo e tempo junto ao casco ou no console. Sair de perto, lutar ou sofrer outro dano cancela o reparo.
	private void TickViagens417(long agora)
	{
		foreach (var (id, trabalho) in _reparos417.ToArray())
		{
			if (!_players.TryGetValue(id, out var p) || !ViagemLivre417(p) || !PodeReparar417(p, trabalho.Nave, AlvoDoReparo417(p), trabalho.Casco))
			{
				_reparos417.Remove(id);
				if (p?.Peer != null) Avisar(p, "Reparo interrompido.");
				continue;
			}
			if (agora < trabalho.Fim) continue;
			_reparos417.Remove(id);
			var n = trabalho.Nave;
			n.Armadura = n.ArmaduraMax;
			if (!Gravar412("naves.json", _naves))
			{
				n.Armadura = trabalho.Casco;
				Avisar(p, "Falha ao gravar o reparo. Tente novamente.");
				continue;
			}
			MandarObras(n.Zona);
			Avisar(p, "Casco restaurado. Os controles e o código de acesso voltaram a funcionar.");
		}
	}

	/// <summary>DEFEITO INJETADO (`--telas481`): o posto volta pro mesmo ponto do guia, como era. Falso em jogo, sempre.</summary>
	internal static bool PostoNaFrenteDeTeste;

	// (2026-12-16, o pedido 417) O servidor envia as coordenadas apenas para a conta dona. Sem a localizacao das orbitas ocultas.
	private void VestirViagem417(ServerPlayer p, Vestes412 v)
	{
		// (2026-12-23, o pedido 481) O POSTO FICA UM TILE A ESQUERDA DO GUIA. Ia no mesmo ponto, e a cena o desenha por cima das pessoas: da Vovo Uranai
		// e do Kai so as pernas apareciam.
		if (GuiaPerto417(p) is { } guia)
			v.Pontos.Add((guia.Pos - new Vec2(PostoNaFrenteDeTeste ? 0 : ZoneCollision.TileSize, 0), guia.Name, 20));
		foreach (var n in _naves)
		{
			if (v.Capitais417.Count >= 256 || !CapitalMinha417(p, n)) continue;
			bool local = n.Zona.Equals(p.Zone);
			var pos = new Vec2(n.X, n.Y);
			if (n.Zona.Name == Sistemas.NomeDeVampa || n.Zona.Name == Yardrat.Nome) continue;
			Vec2? ceu = PosicaoNaGalaxia(n.Zona, pos);
			if (!ceu.HasValue && n.Zona.Kind == ZoneKey.KindProcedural)
				ceu = CorpoGerado.DaZona(SeedDoUniverso, n.Zona)?.Corpo.Pos;
			if (!local && !ceu.HasValue) continue;
			v.Capitais417.Add(new(n.Id, EmPane417(n), local, pos, ceu.HasValue, ceu ?? Vec2.Zero));
		}
	}
}
