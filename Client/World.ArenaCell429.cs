using Godot;
using Jandirus.Core.World;

namespace Jandirus.Client;

public partial class World
{
	// (2026-12-18, o pedido 429) Uma unica peca de cenario, sob os lutadores e presa ao proprio mapa da Terra.
	private void AplicarArenaCell429(int chave)
	{
		if (_zonaAtual is not PlanetaPreFeito terra) return;
		Arena? retangulo = ArenaCell429.Terreno(chave);
		if (_colisao != null) _colisao.TerrenoDoCell429 = retangulo;
		var palco = terra.GetNodeOrNull<NinePatchRect>("ArenaDoCell429");
		// (2026-12-18, o pedido 441) Uma Terra em cache pode voltar sem o palco depois do wipe.
		if (palco != null && palco.Visible && ArenaCell429.Terreno(palco.GetMeta("lote441", 0).AsInt32()) is { } antes && antes != retangulo)
			VegetacaoDoPalco441(terra, antes, null, repor: true);
		if (retangulo is not { } area)
		{
			if (palco != null) palco.Visible = false;
			return;
		}
		if (palco == null)
		{
			// (2026-12-18, o pedido 441) Repetir so os ladrilhos e faixas retas. As quatro torres mantem os pixels da folha.
			palco = new NinePatchRect
			{
				Name = "ArenaDoCell429", ZIndex = -1, MouseFilter = Control.MouseFilterEnum.Ignore,
				PatchMarginLeft = 64, PatchMarginRight = 64, PatchMarginTop = 128, PatchMarginBottom = 128,
				AxisStretchHorizontal = NinePatchRect.AxisStretchMode.Tile, AxisStretchVertical = NinePatchRect.AxisStretchMode.Tile,
				TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
				Texture = GD.Load<Texture2D>("res://Assets/Sprites/Saga429/arena-cell.png")
			};
			terra.AddChild(palco);
		}
		// No PNG a superficie vai de y=72 ate 375 inclusive. Nem as pontas no alto nem os 8 pixels de base contam.
		const int t = ZoneCollision.TileSize, topo = 72, frente = 8;
		Arena piso = ArenaCell429.Piso(area);
		palco.Position = new Vector2(piso.X1 * t, piso.Y1 * t - topo);
		palco.Size = new Vector2(piso.Largura * t, topo + piso.Altura * t + frente);
		palco.SetMeta("lote441", chave);
		palco.Visible = true;
	}

	// (2026-12-18, o pedido 441) Consultar apenas os objetos dos pedacos que cruzam o lote. O chao continua intacto.
	private static void VegetacaoDoPalco441(PlanetaPreFeito terra, Arena area, Rect2I? pedaco, bool repor = false)
	{
		if (terra.Pedacos is not { } dados) return;
		var lote = new Rect2I(area.X1, area.Y1, area.Largura, area.Altura);
		if (pedaco is { } p) lote = lote.Intersection(p);
		if (!lote.HasArea()) return;
		for (int c = 1; c < dados.Camadas.Length; c++)
		{
			if (terra.GetNodeOrNull<TileMapLayer>(dados.Camadas[c]) is not { } camada) continue;
			for (int y = lote.Position.Y / dados.Lado; y <= (lote.End.Y - 1) / dados.Lado; y++)
				for (int x = lote.Position.X / dados.Lado; x <= (lote.End.X - 1) / dados.Lado; x++)
				{
					if (!dados.Achar(x, y, c, out int pos, out int n)) continue;
					for (int i = 0; i < n; i++)
					{
						var celula = dados.Celula(pos, i);
						if (celula.Fonte is not (19 or 21 or 133)) continue;
						var onde = new Vector2I(celula.X, celula.Y);
						if (!lote.HasPoint(onde)) continue;
						int atual = camada.GetCellSourceId(onde);
						if (!repor && atual == celula.Fonte) camada.EraseCell(onde);
						else if (repor && atual < 0) camada.SetCell(onde, celula.Fonte, new Vector2I(celula.Ax, celula.Ay));
					}
				}
		}
	}
}
