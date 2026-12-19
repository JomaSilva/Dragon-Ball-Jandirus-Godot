#if DEBUG
using Godot;
using Jandirus.Core.World;
using Jandirus.Net;
using System.Threading.Tasks;

namespace Jandirus.Client;

public partial class MapaEstelar
{
	// (2026-12-16, o pedido 417) Dados locais da bancada. Nunca altera as coordenadas recebidas, os inventarios ou o save.
	internal static Vestes412? Mostruario417;
}

public partial class MenuJogo
{
	// (2026-12-16, o pedido 417) Os tres controles reais lado a lado, sem exigir a compra do Nav pela conta temporaria da bancada.
	private async Task FotosViagem417(GameClient cli, Func<string, Task> foto)
	{
		var camada = new CanvasLayer { Layer = 124 };
		GetTree().Root.AddChild(camada);
		bool perto = MapaDoLugarNaTela.DePertoDeTeste;
		var mapa = new MapaDoLugarNaTela();
		try
		{
			var terra = Jandirus.Core.World.Espaco.PreFeitos().First(p => p.Nome == "Earth");
			var namek = Jandirus.Core.World.Espaco.PreFeitos().First(p => p.Nome == "Namek");
			var amostra = new Vestes412 { Zona = cli.Zone.Hash };
			const int t = ZoneCollision.TileSize;
			amostra.Capitais417.Add(new(12, false, true, new Vec2(197 * t, 142 * t), true, terra.Pos));
			amostra.Capitais417.Add(new(35, true, true, new Vec2(308 * t, 325 * t), true, terra.Pos));
			amostra.Capitais417.Add(new(67, false, false, Vec2.Zero, true, namek.Pos));
			MapaEstelar.Mostruario417 = amostra;
			Vector2 tela = GetViewport().GetVisibleRect().Size;
			float escala = Math.Min(1f, Math.Min(tela.X / 1080f, tela.Y / 620f));
			camada.Scale = new Vector2(escala, escala);
			Vector2 tamanho = tela / escala;
			var caixa = new PanelContainer { Size = tamanho - new Vector2(64, 52), Position = new Vector2(32, 26) };
			camada.AddChild(caixa);
			Tema.Aplicar(caixa);
			var colunas = new HBoxContainer();
			colunas.AddThemeConstantOverride("separation", 18);
			caixa.AddChild(colunas);

			Label Texto(Control pai, string titulo, Color cor)
			{
				var l = new Label { Text = Idioma.T(titulo) };
				l.AddThemeColorOverride("font_color", cor);
				pai.AddChild(l);
				return l;
			}
			var local = new VBoxContainer { CustomMinimumSize = new Vector2(MapaDoLugarNaTela.Lado, 0) };
			local.AddThemeConstantOverride("separation", 10);
			colunas.AddChild(local);
			Texto(local, "Terra", Tema.Destaque);
			local.AddChild(mapa);
			if (perto) mapa.AlternarVista();
			Texto(local, "Minhas capitais", Tema.Texto);
			Texto(local, "◆  #12", new Color("52f4de"));
			Texto(local, "◆  ! #35", new Color("ff9355"));
			Texto(local, "◆  #67", new Color("52f4de"));
			var principal = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
			colunas.AddChild(principal);
			var titulo = Texto(principal, "Carta estelar", Tema.Destaque);
			var carta = new MapaEstelar { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
			var sistema = new TelaDoSistema { SizeFlagsVertical = Control.SizeFlags.ExpandFill, Visible = false };
			OpcoesViagem417(principal, cli, carta, sistema);
			var filtros = principal.GetChildren().OfType<HFlowContainer>().Single().GetChildren().OfType<OptionButton>().ToArray();
			principal.AddChild(carta);
			principal.AddChild(sistema);
			async Task Pausa() => await ToSignal(GetTree().CreateTimer(.1), SceneTreeTimer.SignalName.Timeout);
			await Pausa();
			for (int i = 0; i < 22 && mapa.EstadoDeTeste != MapasDosLugares.Estado.Pronto; i++) await Pausa();
			carta.VerTudo();
			await foto("mapa-capitais");

			void Escolher(int opcao, int indice)
			{
				filtros[opcao].Select(indice);
				filtros[opcao].EmitSignal(OptionButton.SignalName.ItemSelected, indice);
			}
			Escolher(0, 1);
			Escolher(1, 2);
			Escolher(2, 1);
			carta.VerOMundo(terra);
			await Pausa();
			await foto("mapa-nav-filtros");

			Escolher(0, 0);
			Escolher(1, 0);
			Escolher(2, 2);
			var sol = Sistemas.ComPreFeito.First(s => s.Planeta(s.OrbitaPreFeita).Nome == "Earth");
			titulo.Text = sol.NomeDaEstrela;
			carta.Visible = false;
			sistema.Visible = true;
			await Pausa();
			sistema.Mostrar(sol);
			sistema.ClicarNaOrbita(sol.OrbitaPreFeita);
			await foto("mapa-nav-sistema");
		}
		finally
		{
			MapaEstelar.Mostruario417 = null;
			if (MapaDoLugarNaTela.DePertoDeTeste != perto) mapa.AlternarVista();
			camada.Visible = false;
			camada.QueueFree();
		}
	}
}
#endif
