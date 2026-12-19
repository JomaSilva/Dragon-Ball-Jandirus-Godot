#if DEBUG
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Forms;

namespace Jandirus.Client;

public partial class RoboDaCorDoRastro
{
	// (2026-12-17, o pedido 419) Coordenadas conferidas na arte de frente (walk_south, quadro zero).
	// Conferir tambem a mascara: se ela mesma invadir o tecido ou o olho, comparar apenas o shader com a mascara nao acusa o erro.
	private sealed record Modelo419(string Raca, string Genero, int Indice, string Nome, int OlhoX, int OlhoY, int Cintura, int Top = 0, int CinturaX = 16);

	private static readonly Modelo419[] Modelos419 =
	[
		new("Heran", "Male", 1, "White Male", 13, 11, 23),
		new("Heran", "Female", 0, "Whitefemale", 13, 13, 24, 20),
		new("Heran", "Male", 4, "BaseWhiteMale", 13, 13, 24),
		new("Heran", "Female", 1, "BaseWhiteFemale", 13, 13, 24, 20),
		new("Human", "Male", 0, "NewPaleMale", 13, 13, 24),
		new("Human", "Female", 0, "NewPaleFemale", 13, 13, 24, 20),
		new("Kai", "Male", 0, "Konatsu", 13, 13, 24),
		new("Kai", "Female", 0, "Alien 10", 13, 13, 24, 20),
		new("Majin", "Male", 0, "Majin", 13, 13, 25, CinturaX: 14),
		new("Majin", "Male", 1, "Majin1", 14, 13, 24),
		new("Majin", "Female", 0, "Female Majin", 13, 13, 24, 20),
		new("Majin", "Female", 1, "female majin base (small)", 14, 13, 24, 20),
		new("Majin", "Male", 2, "Kid Buu", 14, 16, 26),
		new("Majin", "Male", 0, "MajinForm5", 14, 15, 26),
	];

	private static readonly string[] Poses419 = ["walk_south", "walk_north", "walk_west", "blast_east", "HUD"];

	// (2026-12-17, o pedido 419) Uma coluna por folha. Materiais do corpo vivo nas quatro poses e o do espelho na ultima.
	// As seis passagens reusam o mesmo boneco e o mesmo espelho para pegar tinta que fica presa ao trocar so a cor.
	private async Task Pele419()
	{
		(string Nome, Rgb? Cor)[] paleta =
		[
			("original", null), ("azul", new Rgb(28, 126, 245)), ("verde", new Rgb(26, 207, 96)),
			("preto", Rgb.Preto), ("branco", Rgb.Branco), ("restaurado", null),
		];
		int n = Modelos419.Length, poses = Poses419.Length;
		var tela = new SubViewport { World2D = new World2D(), Disable3D = true };
		AddChild(tela);
		tela.Size = new Vector2I(n * 32, poses * 32);
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		var fundo = new Color("253040");
		tela.AddChild(new ColorRect { Size = (Vector2)tela.Size, Color = fundo });
		var vivos = new CharacterVisual[n];
		var assinatura = new long?[n];
		var fontes = new string[n];
		var quadros = new Sprite2D[n, poses];
		var pilha = new List<CharacterVisual.CamadaDeFrente>();
		int falhas = 0, pele = 0, intactos = 0, hud = 0, exatos = 0;
		string? primeira = null;
		void Falha(string motivo)
		{
			falhas++;
			primeira ??= motivo;
		}

		try
		{
			for (int i = 0; i < n; i++)
			{
				vivos[i] = new CharacterVisual { Visible = false };
				tela.AddChild(vivos[i]);
				Parar(vivos[i]);
				for (int j = 0; j < poses; j++)
				{
					quadros[i, j] = new Sprite2D { Position = new Vector2(32 * i, 32 * j), Centered = false };
					tela.AddChild(quadros[i, j]);
				}
			}

			foreach ((string nome, Rgb? cor) in paleta)
			{
				for (int i = 0; i < n; i++)
				{
					Modelo419 modelo = Modelos419[i];
					CharacterVisual vis = vivos[i];
					vis.Vestir(_cat, new Appearance { Corpo = modelo.Indice, CorPele = cor }, modelo.Raca, modelo.Genero);
					bool pura = modelo.Nome == "MajinForm5";
					if (pura) vis.CorpoDaForma(CorpoDeForma.MajinPuro);
					var corpo = Camadas(vis).Single(c => c.GetMeta("ordem").AsInt32() == (pura ? 1 : 0));
					SpriteFrames f = corpo.SpriteFrames;
					fontes[i] = pura ? vis.FolhaDoCorpoDaFormaDeTeste : vis.FolhaDoCorpoDeTeste;
					if (VisualCatalog.NomeDoArquivo(fontes[i]) != modelo.Nome) throw new InvalidOperationException($"{modelo.Nome} veio {fontes[i]}");
					vis.PilhaDeFrente(pilha);
					var frente = pilha.Single(c => c.Conduz);
					long atual = vis.AssinaturaDeFrente();
					if (atual == assinatura[i]) Falha($"{modelo.Nome} HUD nao percebeu troca para {nome}");
					assinatura[i] = atual;
					for (int j = 0; j < poses; j++)
					{
						Sprite2D s = quadros[i, j];
						bool espelho = Poses419[j] == "HUD";
						s.Texture = espelho ? frente.Quadro : f.GetFrameTexture(Poses419[j], 0);
						s.SelfModulate = espelho ? frente.Cor : corpo.Modulate * corpo.SelfModulate;
						if (espelho) CharacterVisual.TingirEspelho(s, frente);
						else s.Material = corpo.Material;
					}
				}

				await Quadros(3);
				using Image foto = tela.GetTexture().GetImage();
				foto.Convert(Image.Format.Rgba8);
				if (foto.SavePng($"user://pele419-{nome}.png") != Error.Ok) Falha($"foto {nome}");
				for (int i = 0; i < n; i++)
				{
					Modelo419 modelo = Modelos419[i];
					var sul = (AtlasTexture)quadros[i, 0].Texture;
					string fonte = fontes[i];
					using Image arte = Ler419(sul.Atlas);
					using Image mapa = Ler419(PeleNeutra419.De(fonte) ?? throw new InvalidOperationException($"sem mascara de {modelo.Nome}"));
					if (arte.GetSize() != mapa.GetSize()) throw new InvalidOperationException($"tamanho da mascara de {modelo.Nome}");
					if (nome == "original")
					{
						bool Marcado(int x, int y) => mapa.GetPixel((int)sul.Region.Position.X + x, (int)sul.Region.Position.Y + y).A > 0.5f;
						if (!Marcado(16, 9) || Marcado(modelo.OlhoX, modelo.OlhoY) || Marcado(modelo.CinturaX, modelo.Cintura)
							|| modelo.Top > 0 && Marcado(16, modelo.Top)) Falha($"{modelo.Nome} selecao na testa, olho ou tecido");
					}
					for (int j = 0; j < poses; j++)
					{
						var q = (AtlasTexture)quadros[i, j].Texture;
						Vector2I origem = (Vector2I)q.Region.Position, tamanho = (Vector2I)q.Region.Size;
						int medidos = 0;
						for (int y = 0; y < tamanho.Y; y++)
							for (int x = 0; x < tamanho.X; x++)
							{
								Color original = arte.GetPixel(origem.X + x, origem.Y + y);
								Color cinza = mapa.GetPixel(origem.X + x, origem.Y + y);
								Color obtido = foto.GetPixel(32 * i + x, 32 * j + y);
								Color esperado = original;
								if (cinza.A > 0.5f && original.A > 0.99f && cor is { } tinta)
								{
									medidos++;
									pele++;
									if (Poses419[j] == "HUD") hud++;
									if (C8(cinza.R) != C8(cinza.G) || C8(cinza.R) != C8(cinza.B)) Falha($"{modelo.Nome} mascara colorida");
									if (C8(cinza.R) == 192) exatos++;
									esperado = Esperado419(cinza, tinta);
								}
								else if (original.A > 0.99f && cor != null) intactos++;
								if (original.A < 0.01f) esperado = fundo;
								else if (original.A < 0.99f) continue;
								if (Math.Abs(C8(obtido.R) - C8(esperado.R)) > Folga || Math.Abs(C8(obtido.G) - C8(esperado.G)) > Folga
									|| Math.Abs(C8(obtido.B) - C8(esperado.B)) > Folga)
								{
									primeira ??= $"{modelo.Nome} {Poses419[j]} {nome} ({x},{y}) {obtido.ToHtml(false)} devia {esperado.ToHtml(false)}";
									falhas++;
								}
							}
						if (cor != null && medidos == 0) Falha($"{modelo.Nome} sem pele na pose {Poses419[j]}");
					}
				}
			}
		}
		catch (Exception e) { Falha(e.Message.ReplaceLineEndings(" ")); }
		finally { tela.Free(); }
		Conferir(falhas == 0 && pele > 0 && hud > 0 && intactos > 0 && exatos > 0, "(PELE419.1) 14 folhas, costas, lado, tiro, HUD e troca de cor",
			$"{pele} px de pele ({exatos} em 192, {hud} no HUD), {intactos} preservados, {falhas} desvios {primeira}");
		await Janemba430();
	}

	private static Image Ler419(Texture2D textura)
	{
		Image imagem = textura.GetImage();
		if (imagem.IsCompressed()) imagem.Decompress();
		imagem.Convert(Image.Format.Rgba8);
		return imagem;
	}

	private static Color Esperado419(Color cinza, Rgb tinta)
	{
		int k = C8(cinza.R);
		float Canal(int c) => (k <= 192 ? c * k / 192f : c + (255 - c) * (k - 192) / 255f) / 255f;
		return new Color(Canal(tinta.R), Canal(tinta.G), Canal(tinta.B));
	}

	// (2026-12-18, o pedido 430) As cinco cores originais do DMI. Os olhos, a linha e os demais cinzas nao recebem tinta.
	private static Color CorJanemba430(Color baseDoPixel, Color canal, Rgb? primaria, Rgb? secundaria)
	{
		if (canal.A < 0.5f) return baseDoPixel;
		bool roxo = canal.R > 0;
		int nivel = C8(roxo ? canal.R : canal.G);
		if ((roxo ? primaria : secundaria) is { } tinta)
		{
			float k = nivel / (192f * 255);
			return new Color(Math.Min(1f, tinta.R * k), Math.Min(1f, tinta.G * k), Math.Min(1f, tinta.B * k));
		}
		return (roxo, nivel) switch
		{
			(true, 192) => new Color("a486c8"), (true, 118) => new Color("604886"),
			(false, 192) => new Color("da2c2c"), (false, 144) => new Color("a4161e"), (false, 86) => new Color("620812"),
			_ => throw new InvalidOperationException($"nivel {nivel} de Janemba"),
		};
	}

	// (2026-12-18, o pedido 430) Reaproveitar um boneco e seu espelho por indice. Trocar um canal por vez e depois remover as tintas.
	private async Task Janemba430()
	{
		const string arquivo = "res://Assets/Sprites/Demon430/Janemba.tres";
		string[] poses = ["default_south", "walk_north", "walk_east", "blast_west", "HUD"];
		int[] corpos = [111, 112, 113];
		Rgb azul = new(35, 159, 241), verde = new(44, 224, 101);
		(string Nome, Rgb? A, Rgb? B)[] casos =
		[
			("original", null, null), ("primaria", azul, null), ("duas", azul, verde),
			("secundaria", null, verde), ("extremos", Rgb.Preto, Rgb.Branco), ("restaurado", null, null),
		];
		var tela = new SubViewport { World2D = new World2D(), Disable3D = true };
		AddChild(tela);
		tela.Size = new Vector2I(32 * poses.Length, 32 * corpos.Length);
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		var fundo = new Color("253040");
		tela.AddChild(new ColorRect { Size = (Vector2)tela.Size, Color = fundo });
		var vivos = new CharacterVisual[corpos.Length];
		var assinaturas = new long?[corpos.Length];
		var fotos = new Sprite2D[corpos.Length, poses.Length];
		var pilha = new List<CharacterVisual.CamadaDeFrente>();
		int falhas = 0, roxos = 0, vermelhos = 0, fixos = 0, hud = 0;
		string? primeira = null;
		void Falha(string qual) { falhas++; primeira ??= qual; }
		try
		{
			using Image mapa = Ler419(GD.Load<Texture2D>("res://Assets/Sprites/Demon430/Janemba-cores.png"));
			using Image arte = Ler419(GD.Load<Texture2D>("res://Assets/Sprites/Demon430/Janemba.png"));
			if (mapa.GetSize() != new Vector2I(256, 256) || mapa.GetSize() != arte.GetSize()) throw new InvalidOperationException("atlas de Janemba");
			// Pontos do quadro 36. A regua independe do shader e do desenho da mascara que o alimenta.
			(int X, int Y, int R, int G, string Base)[] pontos =
			[
				(9, 2, 192, 0, "c0c0c0"), (8, 1, 118, 0, "767676"), (8, 10, 0, 192, "c0c0c0"),
				(23, 10, 0, 144, "909090"), (9, 10, 0, 86, "565656"), (7, 1, 0, 0, "010101"),
				(13, 13, 0, 0, "ffff00"), (14, 13, 0, 0, "000066"), (9, 21, 0, 0, "d2d2d2"), (9, 22, 0, 0, "8c8c8c"),
			];
			foreach (var p in pontos)
			{
				Color m = mapa.GetPixel(128 + p.X, 128 + p.Y), original = arte.GetPixel(128 + p.X, 128 + p.Y);
				if ((m.A > 0.5f) != (p.R + p.G > 0) || m.A > 0.5f && (C8(m.R) != p.R || C8(m.G) != p.G || C8(m.B) != 0)
					|| original.A < 0.99f || !original.ToHtml(false).Equals(p.Base, StringComparison.OrdinalIgnoreCase))
					Falha($"selecao ({p.X},{p.Y})");
			}
			for (int i = 0; i < corpos.Length; i++)
			{
				vivos[i] = new CharacterVisual { Visible = false };
				tela.AddChild(vivos[i]);
				Parar(vivos[i]);
				for (int j = 0; j < poses.Length; j++)
				{
					fotos[i, j] = new Sprite2D { Position = new Vector2(32 * j, 32 * i), Centered = false };
					tela.AddChild(fotos[i, j]);
				}
			}
			foreach (var caso in casos)
			{
				for (int i = 0; i < corpos.Length; i++)
				{
					CharacterVisual vivo = vivos[i];
					vivo.Vestir(_cat, new Appearance { Corpo = corpos[i], CorJanemba = caso.A, CorJanemba2 = caso.B }, "Demon", "Male");
					if (vivo.FolhaDoCorpoDeTeste != arquivo) throw new InvalidOperationException($"corpo {corpos[i]} veio {vivo.FolhaDoCorpoDeTeste}");
					var corpo = Camadas(vivo).Single(c => c.GetMeta("ordem").AsInt32() == 0);
					vivo.PilhaDeFrente(pilha);
					var frente = pilha.Single(c => c.Conduz);
					long atual = vivo.AssinaturaDeFrente();
					if (atual == assinaturas[i]) Falha($"HUD {corpos[i]} nao percebeu troca para {caso.Nome}");
					assinaturas[i] = atual;
					for (int j = 0; j < poses.Length; j++)
					{
						Sprite2D s = fotos[i, j];
						bool espelho = poses[j] == "HUD";
						s.Texture = espelho ? frente.Quadro : corpo.SpriteFrames.GetFrameTexture(poses[j], 0);
						s.SelfModulate = espelho ? frente.Cor : corpo.Modulate * corpo.SelfModulate;
						if (espelho) CharacterVisual.TingirEspelho(s, frente);
						else s.Material = corpo.Material;
					}
				}

				await Quadros(3);
				using Image foto = tela.GetTexture().GetImage();
				foto.Convert(Image.Format.Rgba8);
				if (foto.SavePng($"user://janemba430-{caso.Nome}.png") != Error.Ok) Falha($"foto {caso.Nome}");
				for (int i = 0; i < corpos.Length; i++)
				for (int j = 0; j < poses.Length; j++)
				{
					var q = (AtlasTexture)fotos[i, j].Texture;
					bool espelho = poses[j] == "HUD";
					Vector2I origem = (Vector2I)q.Region.Position;
					if (q.Region.Size != new Vector2(32, 32) || j == 0 && origem != new Vector2I(128, 128)) Falha($"corte {poses[j]}");
					// O HUD escolhe a pose aberta mais longa (44), identica a primeira de frente (36).
					if (espelho) origem = new Vector2I(128, 128);
					for (int y = 0; y < 32; y++)
					for (int x = 0; x < 32; x++)
					{
						Color original = arte.GetPixel(origem.X + x, origem.Y + y), m = mapa.GetPixel(origem.X + x, origem.Y + y);
						Color esperado = original.A < 0.5f ? fundo : CorJanemba430(original, m, caso.A, caso.B);
						Color visto = foto.GetPixel(32 * j + x, 32 * i + y);
						if (m.A > 0.5f && m.R > 0 && caso.A != null) roxos++;
						if (m.A > 0.5f && m.G > 0 && caso.B != null) vermelhos++;
						if (m.A < 0.5f && original.A > 0.99f) fixos++;
						if (espelho && m.A > 0.5f) hud++;
						if (Math.Abs(C8(visto.R) - C8(esperado.R)) > Folga || Math.Abs(C8(visto.G) - C8(esperado.G)) > Folga
							|| Math.Abs(C8(visto.B) - C8(esperado.B)) > Folga)
						{
							falhas++;
							primeira ??= $"{corpos[i]} {poses[j]} {caso.Nome} ({x},{y}) {visto.ToHtml(false)} devia {esperado.ToHtml(false)}";
						}
					}
				}
			}
		}
		catch (Exception e) { Falha(e.Message.ReplaceLineEndings(" ")); }
		finally { tela.Free(); }
		Conferir(falhas == 0 && roxos > 0 && vermelhos > 0 && fixos > 0 && hud > 0, "(JAN430.1) Janemba 111 a 113, tintas independentes, olho, linha e HUD",
			$"{roxos} roxos, {vermelhos} vermelhos, {fixos} intactos, {hud} no espelho, {falhas} desvios {primeira}");
	}
}
#endif
