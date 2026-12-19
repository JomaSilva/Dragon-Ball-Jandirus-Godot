// (2026-12-16, o pedido 417) Somente no host descartavel da bancada do painel, montar um canteiro e NPCs para a foto.
#if DEBUG
using Jandirus.Core.World;
namespace Jandirus.Server;

public sealed partial class GameServer
{
	private static bool FotosLocais417(ServerPlayer p) => p.Peer != null && Godot.OS.GetCmdlineArgs().Contains("--painel412teste");
	private readonly List<ServerPlayer> _atoresCampo417 = [];
	internal void MostruarioCampo417(int id, string aba)
	{
		if (!Godot.OS.GetCmdlineArgs().Contains("--painel412teste") || !_players.TryGetValue(id, out var p)) return;
		if (aba == "oficina")
		{
			foreach (var npc in _atoresCampo417)
				if (_players.GetValueOrDefault(npc.Id) == npc) RemoverNpc(npc);
			_atoresCampo417.Clear();
			_trilhas417[p.Zone.Hash] = [];
			MontarCasa417(p);
			return;
		}
		if (aba == "mesa")
		{
			var b = ViajanteDe412(p).Campo;
			b.Ingredientes = [2, 3, 1, 3, 1, 4, 1, 5, 2];
			Preparar417(b, 7, 2, NowMs(), true);
		}
		if (aba != "foto417" || MapaDaZonaOuCatalogo(p.Zone) is not { } mapa || _palcoCampo417) return;
		for (int y = 12; y < mapa.Height - 12; y++)
		for (int x = 12; x < mapa.Width - 12; x++)
		{
			bool livre = true;
			for (int i = x - 6; livre && i <= x + 6; i++)
			for (int j = y - 4; j <= y + 4; j++)
				if (!mapa.ServeDeChao(i,j) || mapa.NasceuDentro(i,j) || BlocoEm(p.Zone,i,j) != null)
				{ livre = false; break; }
			var centro = new Vec2(16 + 32 * x, 16 + 32 * y);
			if (!livre || NaZonaSeguraDoNascimento(p.Zone, centro)) continue;
			_palcoCampo417 = true;
			Vec2 Em(int dx, int dy) => new(centro.X + dx, centro.Y + dy);
			_trilhas417[p.Zone.Hash] =
			[
				new(0, 2, Em(-102, 59), 1), new(1, 3, Em(0, 81), 2), new(2, 3, Em(102, 59), 1),
				new(3, 2, Em(-65, -45), 2), new(4, 3, Em(65, -45), 4)
			];
			MoveToZone(p.Id, p.Zone, centro);
			foreach (int premio in new[] { -1, 4 })
			{
				Desafio417(p, Em(premio < 0 ? -98 : 98, -10), premio, NowMs());
				if (!_guardas417.Remove(p.Id, out var v)) continue;
				v.Npc.UltimoAgressor = 0;
				v.Npc.RancorAte = 0;
				v.Npc.Cerebro = null;
				_atoresCampo417.Add(v.Npc);
			}
			return;
		}
	}
	internal void VisitarCasa417(int id, int lateral)
	{
		var p = _players[id];
		if (!_palcoCampo417 || !FotosLocais417(p)) return;
		var sala = ViajanteDe412(p).Campo.Salas.Values.First(s => s.Zona == p.Zone.Hash && s.Funcao == lateral);
		MoveToZone(p.Id, p.Zone, Centro417(sala) + new Vec2(0, 32));
		if (sala.Funcao == 2)
		{
			p.Ficha.GravMastered = 90;
			p.Ficha.techskill = 100;
			p.Ficha.stamina = p.Ficha.maxstamina;
			LigarSalaDeFoto420(p, sala);
		}
	}
	private bool _palcoCampo417;

	private void MontarCasa417(ServerPlayer p)
	{
		int x = (int)p.Pos.X / 32, y = (int)p.Pos.Y / 32;
		var bolsa = ViajanteDe412(p).Campo;
		var zona = BaseDe(p.Zone);
		for (int i = -6; i <= 6; i++)
		for (int j = -3; j <= 3; j++)
		{
			bool lateral = i is -6 or -2 or 2 or 6;
			bool borda = lateral || j is -3 or 3;
			bool entrada = j == 3 && i is -4 or 0 or 4 || j == 0 && i is -2 or 2;
			var def = Bloco(entrada ? ClasseDeBloco.Porta : borda ? ClasseDeBloco.Parede : ClasseDeBloco.Piso);
			if (def == null || BlocoEm(p.Zone, x+i, y+j) != null) continue;
			var novo = new BlocoDePe
			{
				Tipo = def.Id, Def = def, X = x+i, Y = y+j, ZonaTipo = p.Zone.Kind, ZonaSeed = p.Zone.Seed,
				ZonaNome = p.Zone.Name, DonoNome = p.Name, DonoConta = p.Conta, Resistencia = 10000
			};
			GuardarBloco(novo);
			RefazerNoMapa(zona, novo);
			AnunciarBloco(zona, novo);
		}
		for (int i = 0; i < 3; i++)
		{
			var s = new Sala417 { X = x + (i-1)*4, Y = y-1, Zona = p.Zone.Hash, Funcao = i, Grau = 2 };
			if (i == 1) { s.Bichos = s.Qualidade = 2; bolsa.Rebanho[1] = 1; }
			bolsa.Salas[$"{s.Zona}/{s.X}/{s.Y}"] = s;
		}
		if (NoComodo417(p, bolsa) is not { Funcao: 1 }) throw new InvalidOperationException("Fazenda fora da sala");
	}
}
#endif
