// (2026-12-17, o pedido 420) A maquina e fixa no recinto. O livro da Oficina guarda apenas suas melhorias.
using Jandirus.Core.Economia;
using Jandirus.Core.Tech;
using Jandirus.Core.World;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	private readonly Dictionary<Sala417, (ServerPlayer Dono, Obra Campo)> _salasLigadas420 = [];
	private static double TetoDaSala420(double tech) => TetoPorTecnologia.ForcaDaGravidade(tech, Interacoes.TetoDeGravidade);
	private static double ProximaForca420(double atual, double teto) => Math.Min(Math.Round(atual * 1.2), teto);

	// (2026-12-17, o pedido 420) A sobreposicao das portateis continua somando ate 100x. Nem ela nem outra camara multiplicam a maquina fixa.
	// O planeta entra na ficha em separado. A anomalia local tambem independe da potencia das maquinas.
	private static double CampoEfetivo420(double comum, double sala, double anomalia) =>
		Math.Max(Math.Min(comum, Interacoes.TetoDaMaquinaComum), Math.Min(sala, Interacoes.TetoDeGravidade)) + anomalia;

	private static bool LerPedido420(string texto, double max, out int valor) =>
		int.TryParse(texto, out valor) && valor >= 0 && valor <= max && valor <= Interacoes.TetoDeGravidade;

	private bool ComprarDaSala420(ServerPlayer p, GravidadeDaObra g, bool trava, Tela412? tela = null)
	{
		double proxima = ProximaForca420(g.Max, TetoDaSala420(p.Ficha.techskill));
		if (trava ? g.Trava : proxima <= g.Max) return false;
		double custo = trava ? CustoDaTravaDeSeguranca : CustoDeForca(g);
		if (!Cobrar(p, custo, Moeda.Zeni))
		{
			tela?.FaltaZeni426(custo, p.Ficha.Zeni);
			return false;
		}
		if (trava) g.Trava = true;
		else g.Max = proxima;
		return true;
	}

	private void MaquinaDaSala420(ServerPlayer p, Sala417 s, string cmd, string texto, Tela412 t, Func<string, string> acao)
	{
		var g = s.Gravidade420 ??= new();
		g.Max = Math.Clamp(g.Max, TetoPorTecnologia.GravidadeDeFabrica, Interacoes.TetoDeGravidade);
		if (cmd == acao("gravidade"))
		{
			if (!LerPedido420(texto, g.Max, out int valor)) Avisar(p, $"Digite um número inteiro de 0 a {g.Max:0}.");
			else if (valor == 0) DesligarSala420(s);
			else if (g.MudaEm != 0) Avisar(p, "a máquina já está mudando de gravidade: espere ela assentar.");
			else ProgramarSala420(p, s, g, valor);
		}
		else if (cmd == acao("forcaZeni") || cmd == acao("travaZeni"))
		{
			if (ComprarDaSala420(p, g, cmd == acao("travaZeni"), t)) Persistir(p);
			else if (t.Quadro.Aviso426.Length == 0) Avisar(p, "Confira seu saldo de zeni e o limite da sua tecnologia.");
		}

		double proxima = ProximaForca420(g.Max, TetoDaSala420(p.Ficha.techskill));
		t.Linha($"Máquina fixa · {g.Grav:0}x agora · capacidade {g.Max:0}x de 500x");
		t.Botao(acao("gravidade"), g.MudaEm != 0 ? $"Mudando para {g.Pedida:0}x · digite 0 para cancelar" : "Ajustar gravidade · 0 desliga",
			$"Gravidade de 0 a {g.Max:0}");
		if (proxima > g.Max)
			t.Cobrar426(acao("forcaZeni"), $"Melhorar para {proxima:0}x por {CustoDeForca(g):N0} zeni", CustoDeForca(g));
		else if (g.Max < Interacoes.TetoDeGravidade)
			t.Linha($"Tecnologia necessária para melhorar: {Math.Floor(g.Max / 5) + 1:0}");
		if (!g.Trava)
			t.Cobrar426(acao("travaZeni"), $"Desligar ao desmaiar · instalar trava por {CustoDaTravaDeSeguranca:N0} zeni", CustoDaTravaDeSeguranca);
		else t.Linha("Trava instalada · desliga se alguém desmaiar.");
	}

	private void ProgramarSala420(ServerPlayer p, Sala417 s, GravidadeDaObra g, int valor)
	{
		var campo = new Obra { Id = -p.Id, Tipo = "Gravity", X = Centro417(s).X, Y = Centro417(s).Y, Aparafusada = true, Gravidade = g };
		campo.PorZona(p.Zone);
		if (PorQueNaoRende(campo) is { } motivo) { Avisar(p, motivo); return; }
		g.DaSala420 = true;
		g.Grav = 0;
		g.Pedida = valor;
		g.PedidaPor = p.NomeVisto;
		g.MudaEm = NowMs() + (long)(CampoDeGravidade.SegundosAteMudar * 1000);
		_salasLigadas420[s] = (p, campo);
		LerOsCampos();
		if (g.MudaEm > 0) AnunciarAVista(campo, "máquina de gravidade: a gravidade muda em cinco segundos.");
	}

	private static void ZerarSala420(Sala417 sala)
	{
		if (sala.Gravidade420 is not { } g) return;
		g.Grav = g.Pedida = 0;
		g.MudaEm = 0;
		g.Cheias = null;
	}

	private void DesligarSala420(Sala417 s)
	{
		ZerarSala420(s);
		if (_salasLigadas420.Remove(s)) LerOsCampos();
	}

	private void DesligarSalas420(ServerPlayer dono)
	{
		bool mudou = false;
		foreach (var (sala, ativa) in _salasLigadas420)
		{
			if (ativa.Dono != dono) continue;
			ZerarSala420(sala);
			mudou |= _salasLigadas420.Remove(sala);
		}
		if (mudou) LerOsCampos();
	}

	// (2026-12-17, o pedido 420) Alcance em caixa so para o protocolo, que leva deslocamentos de um byte com sinal. O piso decide o alcance real.
	// Mesmo o corredor de 144 casas cabe quando o centro da caixa fica no meio dele.
	private static void PisoDoCampo420(Obra campo, GravidadeDaObra g, HashSet<(int, int)> piso)
	{
		int x0 = piso.Min(c => c.Item1), x1 = piso.Max(c => c.Item1), y0 = piso.Min(c => c.Item2), y1 = piso.Max(c => c.Item2);
		const int tile = ZoneCollision.TileSize;
		campo.X = ((x0 + x1) / 2 + .5f) * tile;
		campo.Y = ((y0 + y1) / 2 + .5f) * tile - MoveRules.FeetOffsetY;
		g.Range = Math.Max(x1 - x0, y1 - y0) + 2;
		g.Cheias = piso;
		int marca = piso.Count;
		foreach (var (x, y) in piso) marca += HashCode.Combine(x, y);
		g.MarcaDoLiquido = marca;
	}

	private bool RegistroDaSala420(ServerPlayer p, Sala417 s, HashSet<(int, int)> piso) =>
		NaveGrande.EhInterior(p.Zone, out _) ? CapitalDoDono420(p)?.Camara420 == s
		: _m412.Aventuras.Pessoas.TryGetValue(p.Assinatura, out var ficha) && Dentro417(ficha.Campo, s.Zona, piso) is [var unica] && unica == s;

	// (2026-12-17, o pedido 420) Revalidar a porta, as paredes, a zona e o dono mesmo quando ninguem abre a Oficina.
	private void LerSalas420(long agora)
	{
		foreach (var (s, ativa) in _salasLigadas420)
		{
			var (p, campo) = ativa;
			if (s.Gravidade420 is not { } g || g.Grav <= 0 && g.MudaEm == 0 || s.Funcao != 2 || s.Zona != p.Zone.Hash
				|| _players.GetValueOrDefault(p.Id) != p || Piso417(p, s.X, s.Y) is not { } piso || !RegistroDaSala420(p, s, piso)
				|| NaZonaSeguraDoNascimento(p.Zone, Centro417(s)) || LugarDeObra.NaoRendeAqui(p.Zone, "Gravity"))
			{
				ZerarSala420(s);
				_salasLigadas420.Remove(s);
				continue;
			}
			PisoDoCampo420(campo, g, piso);
			if (g.MudaEm != 0)
			{
				if (agora < g.MudaEm) continue;
				g.MudaEm = 0;
				g.Grav = Math.Clamp(g.Pedida, 0, Math.Min(g.Max, Interacoes.TetoDeGravidade));
				AnunciarAVista(campo, $"{g.PedidaPor} ajusta a gravidade para {g.Grav:0}x.");
			}
			if (g.Grav > 0) _camposLigados.Add(campo);
		}
	}

	private IEnumerable<Obra> MaquinasComTrava420() =>
		_salasLigadas420.Count == 0 ? _noChao : _noChao.Concat(_salasLigadas420.Values.Select(s => s.Campo));

#if DEBUG
	private void LigarSalaDeFoto420(ServerPlayer p, Sala417 s, double grav = 80, double max = 100)
	{
		var g = s.Gravidade420 ??= new();
		g.Max = max;
		ProgramarSala420(p, s, g, (int)grav);
		g.MudaEm = NowMs() - 1;
		LerOsCampos();
	}
#endif
}
