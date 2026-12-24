#if DEBUG
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Forms;

namespace Jandirus.Client;

public partial class RoboDaCorDoRastro
{
	// (2026-12-17, o pedido 419) Coordenadas conferidas na arte de frente (walk_south, quadro zero).
	// Conferir tambem a mascara: se ela mesma invadir o tecido ou o olho, comparar apenas o shader com a mascara nao acusa o erro.
	// (2026-12-23, o pedido 481) Refeitas no quadro 4 da base nova. O molde e um so e os pontos se repetem: testa (16,9), olho (13,13), calca
	// (16,24) e o top das mulheres (16,19). A forma pura tem o rosto mais baixo e nenhum tecido desenhado: cintura 0.
	private sealed record Modelo419(string Raca, string Genero, int Indice, string Nome, int OlhoX = 13, int OlhoY = 13, int Cintura = 24, int Top = 0);

	private static readonly Modelo419[] Modelos419 =
	[
		new("Heran", "Male", 1, "White Male"),
		new("Heran", "Female", 0, "Whitefemale", Top: 19),
		new("Heran", "Male", 4, "BaseWhiteMale"),
		new("Heran", "Female", 1, "BaseWhiteFemale", Top: 19),
		new("Human", "Male", 0, "NewPaleMale"),
		new("Human", "Female", 0, "NewPaleFemale", Top: 19),
		new("Kai", "Male", 0, "Konatsu"),
		new("Kai", "Female", 0, "Alien 10", Top: 19),
		new("Majin", "Male", 0, "Majin"),
		new("Majin", "Male", 1, "Majin1"),
		new("Majin", "Female", 0, "Female Majin", Top: 19),
		new("Majin", "Female", 1, "female majin base (small)", Top: 19),
		new("Majin", "Male", 2, "Kid Buu"),
		new("Majin", "Male", 0, "MajinForm5", OlhoY: 18, Cintura: 0),
	];

	// (2026-12-23, o pedido 481) O Fat Boo da saga conserva a arte antiga: a mascara dele so tem pele, e a luz acima de 192 anda em 255 passos.
	private static readonly Modelo419 FatBoo481 = new("Majin", "Male", 101, "Majin - Form 1", 13, 12, 25);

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
		Modelo419[] modelos = [.. Modelos419, FatBoo481];
		int n = modelos.Length, poses = Poses419.Length;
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
					Modelo419 modelo = modelos[i];
					CharacterVisual vis = vivos[i];
					vis.Vestir(_cat, new Appearance { Corpo = modelo.Indice, CorPele = cor }, modelo.Raca, modelo.Genero);
					bool pura = modelo.Nome == "MajinForm5";
					if (pura) vis.CorpoDaForma(CorpoDeForma.MajinPuro);
					var corpo = Camadas(vis).Single(c => c.GetMeta("ordem").AsInt32() == (pura ? 1 : 0));
					SpriteFrames f = corpo.SpriteFrames;
					fontes[i] = pura ? vis.FolhaDoCorpoDaFormaDeTeste : vis.FolhaDoCorpoDeTeste;
					if (VisualCatalog.NomeDoArquivo(fontes[i]) != modelo.Nome) throw new InvalidOperationException($"{modelo.Nome} veio {fontes[i]}");
					if (f.HasMeta("g480") != (i < Modelos419.Length)) throw new InvalidOperationException($"{modelo.Nome} trocou de arte");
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
					Modelo419 modelo = modelos[i];
					bool nova = i < Modelos419.Length;
					var sul = (AtlasTexture)quadros[i, 0].Texture;
					string fonte = fontes[i];
					using Image arte = Ler419(sul.Atlas);
					using Image mapa = Ler419(PeleNeutra419.De(fonte) ?? throw new InvalidOperationException($"sem mascara de {modelo.Nome}"));
					if (arte.GetSize() != mapa.GetSize()) throw new InvalidOperationException($"tamanho da mascara de {modelo.Nome}");
					if (nome == "original")
					{
						// (2026-12-23, o pedido 481) Na base nova a pele e a casa 0, a calca a 1, o top qualquer outra, e o olho nao tem casa.
						Color Mapa(int x, int y) => mapa.GetPixel((int)sul.Region.Position.X + x, (int)sul.Region.Position.Y + y);
						bool testa = nova ? Casa481(Mapa(16, 9)) == 0 : Mapa(16, 9).A > 0.5f;
						bool calca = modelo.Cintura == 0 || (nova ? Casa481(Mapa(16, modelo.Cintura)) == 1 : Mapa(16, modelo.Cintura).A == 0);
						bool top = modelo.Top == 0 || Casa481(Mapa(16, modelo.Top)) > 0;
						if (!testa || Mapa(modelo.OlhoX, modelo.OlhoY).A > 0 || !calca || !top) Falha($"{modelo.Nome} selecao na testa, olho ou tecido");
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
								if ((nova ? Casa481(cinza) == 0 : cinza.A > 0.5f) && original.A > 0.99f && cor is { } tinta)
								{
									medidos++;
									pele++;
									if (Poses419[j] == "HUD") hud++;
									if (C8(cinza.R) != C8(cinza.G) || C8(cinza.R) != C8(cinza.B)) Falha($"{modelo.Nome} mascara colorida");
									if (C8(cinza.R) == 192) exatos++;
									esperado = nova ? Familia481(cinza, tinta) : Esperado419(cinza, tinta);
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
		Conferir(falhas == 0 && pele > 0 && hud > 0 && intactos > 0 && exatos > 0,
			"(PELE419.1) 14 folhas novas e a antiga do Fat Boo: costas, lado, tiro, HUD e troca de cor",
			$"{pele} px de pele ({exatos} em 192, {hud} no HUD), {intactos} preservados, {falhas} desvios {primeira}");
		await Janemba430();
		await Enrage464();
		await Enrage465();
	}

	// (2026-12-23, o pedido 481) O mapa da base nova guarda a familia em oitavos de alfa: 0 e a pele, 1 a calca, e -1 e o ponto sem tinta. A luz
	// acima de 192 anda em 209 passos, como na roupa.
	private static int Casa481(Color mapa) => (int)Math.Round(mapa.A * 8) - 1;
	private static Color Familia481(Color mapa, Rgb tinta) => Esperado419(mapa, tinta, 209f);

	// (2026-12-23, o pedido 481) O grito da base nova e o `superform` de frente, o quadro 97 da folha.
	private static readonly Rect2 Grito481 = new(32, 192, 32, 32);

	// (2026-12-23, o pedido 481) O ROSTO DO GRITO de cada desenho novo: o olho, a boca aberta e a lingua, conferidos na arte. Cada ponto vale tambem
	// espelhado em `Eixo - X`, sai sempre na cor da arte e nao pertence a familia nenhuma. A forma pura e a dourada nao abrem a boca.
	private static (int Eixo, (int X, int Y, string Cor)[] Pontos) Rosto481(string desenho)
	{
		(int, (int X, int Y, string Cor)[]) De(int eixo, params (int X, int Y, string Cor)[] pontos) => (eixo, pontos);
		(int, (int X, int Y, string Cor)[]) Comum(string branco, string iris) =>
			De(31, (13, 10, branco), (14, 10, iris), (12, 11, "99ffff"), (13, 11, "ccffff"), (15, 12, "330200"), (15, 13, "330200"));
		return desenho switch
		{
			"Homem" or "Mulher" or "Kaio mulher" or "Skully" or "Demonio" or "Yardrat" => Comum("fffbf0", "292929"),
			"Majin homem 1" => Comum("1b1421", "ff283e"),
			"Majin homem 2" => Comum("fef9ef", "fffce5"),
			"Majin mulher 1" => Comum("fef9ef", "8e164a"),
			"Majin mulher 2" => Comum("fef9ef", "b41f60"),
			"Kid Boo" => Comum("fef9ef", "e0233b"),
			"Majin forma 2" => Comum("1b1421", "fceba3"),
			"Majin forma 3" => Comum("1b1421", "f12836"),
			"Majin forma 4" => Comum("1b1421", "ff3746"),
			"Konatsu" => De(31, (13, 10, "ffffff"), (14, 10, "292929"), (15, 12, "191919"), (15, 13, "191919")),
			"Namek" or "Kanassan" => De(31, (13, 10, "fffbf0"), (14, 10, "292929"), (15, 12, "330200"), (15, 13, "330200")),
			"Immecka" => De(31, (13, 10, "fffcf2"), (14, 10, "c1207c"), (15, 12, "002233"), (15, 13, "002233")),
			"Makyo" => De(30, (13, 15, "fffbf0"), (14, 15, "292929"), (12, 16, "99ffff"), (13, 16, "ccffff"), (14, 17, "330200"), (15, 18, "330200")),
			"Majin forma pura" => De(30, (13, 16, "292929"), (13, 17, "292929"), (14, 17, "ff0000")),
			"Frost dourado" => De(31, (13, 11, "ffffff"), (14, 11, "ff0000")),
			"Janemba" => De(31, (13, 10, "ffff00"), (14, 10, "000066"), (15, 12, "fcfdfd"), (15, 13, "110e19"), (15, 14, "ce1a23")),
			"Bio semiperfeito" => De(31, (13, 11, "ccffff"), (14, 11, "99ffff"), (15, 12, "330200"), (15, 13, "330200"), (15, 14, "ce1a23")),
			"Bio imperfeito" or "Bio perfeito" =>
				De(31, (13, 12, "ccffff"), (14, 12, "99ffff"), (15, 13, "330200"), (15, 14, "330200"), (15, 15, "ce1a23")),
			_ => throw new InvalidOperationException("rosto do grito sem medida: " + desenho),
		};
	}

	// Quantos pontos do rosto recebem tinta, ou sairam da cor da arte na folha ou na foto (`onde` e o canto do quadro nela).
	private static int RostoErrado481(string caminho, Image arte, Image mapa, Image foto, Vector2I onde)
	{
		var (eixo, pontos) = Rosto481(PaletaCorpo481.Da(caminho)!.Png.GetFile());
		int errados = 0;
		foreach ((int lado, int y, string cor) in pontos)
			foreach (int x in new[] { lado, eixo - lado })
			{
				Vector2I dentro = (Vector2I)Grito481.Position + new Vector2I(x, y);
				Color desenho = arte.GetPixelv(dentro);
				if (mapa.GetPixelv(dentro).A > 0 || desenho.A < 0.99f || !desenho.ToHtml(false).Equals(cor, StringComparison.OrdinalIgnoreCase)
					|| Longe(foto.GetPixelv(onde + new Vector2I(x, y)), new Color(cor))) errados++;
			}
		return errados;
	}

	// A sobrancelha no grito: os quatro pontos do traco, fora de toda familia de tinta, num mapa do tamanho da folha.
	private static bool SobrancelhaCerta481(Texture2D traco, Texture2D pele, Texture2D atlas)
	{
		if (traco.GetSize() != atlas.GetSize()) return false;
		using var sobrancelha = Ler419(traco);
		using var mapa = Ler419(pele);
		int marcas = 0;
		for (int y = 0; y < 32; y++)
			for (int x = 0; x < 32; x++)
			{
				Vector2I dentro = (Vector2I)Grito481.Position + new Vector2I(x, y);
				if (sobrancelha.GetPixelv(dentro).R < 0.5f) continue;
				if (y != 8 || x is not (12 or 13 or 18 or 19) || mapa.GetPixelv(dentro).A > 0) return false;
				marcas++;
			}
		return marcas == 4;
	}

	// (2026-12-20, o pedido 464) O grito e uma pose unica da folha do corpo. Tocar aqui sem criar um gatilho na partida.
	// (2026-12-23, o pedido 481) As 20 folhas sao da base nova. O MAX perdeu o estado antigo que esta prova comparava (`enrage_original`): a folha
	// que ele veste agora so tem as poses comuns.
	private async Task Enrage464()
	{
		const int lado = 32, colunas = 5, total = 20;
		var tela = new SubViewport { World2D = new World2D(), Disable3D = true, Size = new Vector2I(colunas * lado, total / colunas * lado) };
		AddChild(tela);
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		tela.AddChild(new ColorRect { Size = (Vector2)tela.Size, Color = new Color("35495f") });
		var atores = new CharacterVisual[total];
		var poses = new AnimatedSprite2D[total];
		var nomes = new string[total];
		var areas = new Vector2I[total];
		var tinta = new Rgb(38, 160, 227);
		var outra = new Rgb(253, 174, 41);
		bool Perto(Color x, Color y) => Math.Abs(C8(x.R) - C8(y.R)) <= Folga && Math.Abs(C8(x.G) - C8(y.G)) <= Folga && Math.Abs(C8(x.B) - C8(y.B)) <= Folga;
		try
		{
			for (int i = 0; i < total; i++)
			{
				var origem = new Vector2I(i % colunas * lado, i / colunas * lado);
				areas[i] = origem;
				var v = atores[i] = new CharacterVisual { Visible = false };
				tela.AddChild(v);
				Parar(v);
				var pose = poses[i] = new AnimatedSprite2D { Centered = false, Position = origem };
				tela.AddChild(pose);
			}

			foreach (bool pintar in new[] { false, true })
			{
				for (int i = 0; i < total; i++)
				{
					var v = atores[i];
					var ap = new Appearance();
					var forma = CorpoDeForma.Nenhum;
					if (i < Modelos419.Length)
					{
						Modelo419 modelo = Modelos419[i];
						ap.Corpo = modelo.Indice;
						if (pintar) ap.CorPele = tinta;
						v.Vestir(_cat, ap, modelo.Raca, modelo.Genero);
						if (modelo.Nome == "MajinForm5") forma = CorpoDeForma.MajinPuro;
					}
					else if (i == 14)
					{
						ap.Corpo = 111;
						if (pintar) { ap.CorJanemba = tinta; ap.CorJanemba2 = outra; }
						v.Vestir(_cat, ap, "Demon", "Male");
					}
					else
					{
						int bio = i - 14;
						ap.Corpo = Math.Min(bio, 3);
						if (pintar)
							for (int j = 0; j < Appearance.CanaisBio448(bio); j++) ap.PintarBio448(bio, j, j % 2 == 0 ? tinta : outra);
						v.Vestir(_cat, ap, "BioAndroid", "Male");
						forma = bio switch { 4 => CorpoDeForma.BioGolden, 5 => CorpoDeForma.BioMax, _ => CorpoDeForma.Nenhum };
					}
					bool troca = forma != CorpoDeForma.Nenhum;
					if (troca) v.CorpoDaForma(forma);
					nomes[i] = troca ? v.FolhaDoCorpoDaFormaDeTeste : v.FolhaDoCorpoDeTeste;
					var corpo = Camadas(v).Single(c => c.GetMeta("ordem").AsInt32() == (troca ? 1 : 0));
					var f = corpo.SpriteFrames;
					if (!f.HasAnimation("enrage") || f.GetFrameCount("enrage") != 1 || f.GetAnimationLoopMode("enrage") != SpriteFrames.LoopMode.Linear)
						throw new InvalidOperationException(nomes[i] + " sem pose unica enrage");
					var pose = poses[i];
					pose.SpriteFrames = f;
					pose.Material = corpo.Material;
					pose.SelfModulate = corpo.Modulate * corpo.SelfModulate;
					pose.Play("enrage");
				}
				if (nomes.Distinct().Count() != total || PeleNeutra419.IndiceBio448(nomes[^1]) != 5)
					throw new InvalidOperationException("folha repetida ou MAX ausente");
				await Quadros(3);
				using Image foto = tela.GetTexture().GetImage();
				foto.Convert(Image.Format.Rgba8);
				string modo = pintar ? "tinta" : "natural";
				if (foto.SavePng($"user://enrage464-{modo}.png") != Error.Ok) throw new InvalidOperationException("foto " + modo);
				for (int i = 0; i < total; i++)
				{
					var pose = poses[i];
					var q = (AtlasTexture)pose.SpriteFrames.GetFrameTexture("enrage", 0);
					string nome = VisualCatalog.NomeDoArquivo(nomes[i]);
					if (pose.Animation != "enrage" || pose.Frame != 0 || q.Region != Grito481
						|| ((AtlasTexture)pose.SpriteFrames.GetFrameTexture("superform_south", 0)).Region != Grito481)
						throw new InvalidOperationException("quadro " + nome);
					using var mapa = Ler419(PeleNeutra419.De(nomes[i]) ?? throw new InvalidOperationException("mascara " + nome));
					using var arte = Ler419(q.Atlas);
					if (mapa.GetSize() != arte.GetSize()) throw new InvalidOperationException("tamanho " + nome);
					var origem = (Vector2I)q.Region.Position;
					int marcados = 0, desvios = 0, rosto = RostoErrado481(nomes[i], arte, mapa, foto, areas[i]);
					for (int y = 0; y < lado; y++)
					for (int x = 0; x < lado; x++)
					{
						Color cor = arte.GetPixel(origem.X + x, origem.Y + y), m = mapa.GetPixel(origem.X + x, origem.Y + y);
						Color visto = foto.GetPixel(areas[i].X + x, areas[i].Y + y);
						if (m.A > 0) marcados++;
						if (cor.A < 0.99f) { if (m.A > 0) desvios++; continue; }
						Color esperado = cor;
						int casa = Casa481(m);
						if (pintar && i == 14) esperado = Janemba481(cor, m, tinta, outra);
						else if (pintar && casa >= 0 && i > 14)
						{
							if (casa >= Appearance.CanaisBio448(i - 14)) { desvios++; continue; }
							esperado = Familia481(m, casa % 2 == 0 ? tinta : outra);
						}
						else if (pintar && casa == 0) esperado = Familia481(m, tinta);
						if (!Perto(visto, esperado)) desvios++;
					}
					Conferir(marcados > 0 && desvios == 0 && rosto == 0, $"E464. {nome} {modo}",
						$"{marcados} pixels de mascara, {desvios} desvios, {rosto} pontos do rosto errados");
				}
			}
		}
		catch (Exception e) { Conferir(false, "E464. enrage nas 20 folhas", e.Message.ReplaceLineEndings(" ")); }
		finally { tela.Free(); }
	}

	// (2026-12-20, o pedido 465) Assinatura dos quadros anteriores, em ordem de animacao. O RGB de um pixel invisivel nao conta.
	// (2026-12-23, o pedido 481) As oito de gente sao da base nova. A referencia saiu da arte colorida aprovada no pedido 480, sem passar pelo PNG
	// cinza nem pela tabela que hoje a remontam. As das mulheres descontam os 32 pontos da roupa de baixo que apareciam por fora de qualquer roupa.
	private static readonly Dictionary<string, string> Originais465 = new(StringComparer.Ordinal)
	{
		["NewTanMale"] = "5AC576DD57A81FB0AAB48FEFE2E4974C25BF1FA34BD273BCC37262C9702325E5",
		["NewBlackMale"] = "9DA428AFB5598C6407A9674017ADF7FF5792BEFB98E2313A32512E39388F20B8",
		["NewTanFemale"] = "C6CA8A168DA5B873936B448739D9F97FD9552595EC4BC242332A87EB053EE7F6",
		["NewBlackFemale"] = "1BC5F2D4F344EFB5CAB822DC9E745E30676543D923303F7797F913443855800B",
		["BaseTanMale"] = "5AC576DD57A81FB0AAB48FEFE2E4974C25BF1FA34BD273BCC37262C9702325E5",
		["BaseBlackMale"] = "9DA428AFB5598C6407A9674017ADF7FF5792BEFB98E2313A32512E39388F20B8",
		["BaseTanFemale"] = "C6CA8A168DA5B873936B448739D9F97FD9552595EC4BC242332A87EB053EE7F6",
		["BaseBlackFemale"] = "1BC5F2D4F344EFB5CAB822DC9E745E30676543D923303F7797F913443855800B",
		["Changeling Form 3"] = "BB66BC6A78967D455854771C67D211F98E9D883DF7BBB74D98DEF0E36BC8D9EE",
		["Changeling Form 4 Orange"] = "0EB52E2160A7176F71DDF77B480B6BDCE94E77772A7EBB80E571126F5ABE5739",
		["Changeling Form 4"] = "6656B4BAF4C90F6B731DB9838BE928B66F5FEA6DE900914AAB719FA871225327",
		["Changeling Frieza Form 3, 2"] = "BB66BC6A78967D455854771C67D211F98E9D883DF7BBB74D98DEF0E36BC8D9EE",
		["Changeling Full Power"] = "B3870B243586E94B2F9C09AD324BBE1E62BEE9AEB9AB819D42F62D195FE082AC",
		["Changeling"] = "C273ECA004DA760DDD4F2BB3527F94509709BE98044B3B16A385B085EE41FBD1",
		["Changling - Form 2 Orange"] = "C7B98CBECEB6D94245AC5C8C09748419F44FACBF25BB6E27B49A75F2C6927A8C",
		["Changling - Form 3"] = "A15732CAAD3CD37781054629444DA24205038AFA7F14C5E2A1D498D10AFD03FF",
		["Changling - Form 6"] = "FBA145FBC9B4410CF5E670F53FBF962D1EA62837C0F5DD48D9D7E775DC30D279",
		["Cooler Form 4"] = "4B17F59B01F883E4EE56A04C0D0285A2B2C39230D6D9CAFFCAC56C298FF85B74",
		["Frostdemon Kold"] = "EFBC6AF607B458818D2EE2C6D9A813A578BD8C8E1C7C584F0503E87850440080",
		["Frostdemon Koola"] = "52A588857FF1743B903F3CCF8408CBAC3D1959C0191EA71E8C27F2E5A2180365",
		["Frostdemon"] = "C273ECA004DA760DDD4F2BB3527F94509709BE98044B3B16A385B085EE41FBD1",
		["King Kold Form 2 Orange"] = "C22643A94113E1CA5013274F950A0EF4CE531D59B001116748474BC9967AAF35",
		["King Kold Form 2"] = "228C25900EED55A5B277C012836FEF0A17F2158084D923D0B672F41BFFA4703F",
		["Koola Final Form"] = "BA3DF9A33388952B92836DB06AB1055AB08EF474A6E764DBC195467BDD66D176",
	};

	private static string Assinatura465(SpriteFrames f, Image arte)
	{
		using var fluxo = new System.IO.MemoryStream();
		byte[] px = arte.GetData();
		int largura = arte.GetWidth();
		foreach (string nome in f.GetAnimationNames().Where(a => a != "enrage").OrderBy(a => a, StringComparer.Ordinal))
		for (int i = 0; i < f.GetFrameCount(nome); i++)
		{
			Rect2I r = (Rect2I)((AtlasTexture)f.GetFrameTexture(nome, i)).Region;
			for (int y = r.Position.Y; y < r.End.Y; y++)
			for (int x = r.Position.X; x < r.End.X; x++)
			{
				int j = 4 * (largura * y + x);
				if (px[j + 3] != 0) fluxo.Write(px, j, 4);
				else fluxo.WriteByte(0);
			}
		}
		return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fluxo.ToArray()));
	}

	// (2026-12-20, o pedido 465) Conferir o catalogo real de bases, inclusive as formas iniciais de Frost e as adquiridas depois.
	// (2026-12-23, o pedido 481) 22 destas folhas sao da base nova: o grito e o quadro 97, o rosto e o do `Rosto481`, a tinta vai por familia e a
	// sobrancelha sai da tabela do corpo. As outras 76 seguem a prova de sempre.
	private async Task Enrage465()
	{
		const int largura = 36, altura = 42, colunas = 10;
		var antigas = Modelos419.Select(m => m.Nome).ToHashSet(StringComparer.Ordinal);
		var caminhos = _cat.Corpos.Where(k => k.Key is not ("Android" or "SpiritDoll")).SelectMany(k => k.Value.Masculino.Concat(k.Value.Feminino))
			.Concat(Jandirus.Core.Races.FormasDeFrost.Catalogo.Select(Jandirus.Core.Races.FormasDeFrost.Caminho))
			.Append(VisualCatalog.CorpoDoNeoTuffle).Concat(Jandirus.Core.Races.SagaDoMajin.Corpos)
			.Where(c => !antigas.Contains(VisualCatalog.NomeDoArquivo(c))).Distinct().ToArray();
		int total = caminhos.Length;
		if (total != 98) { Conferir(false, "E465. catalogo", $"{total} de 98"); return; }
		var tela = new SubViewport { World2D = new World2D(), Disable3D = true, Size = new Vector2I(colunas * largura, (total + colunas - 1) / colunas * altura) };
		AddChild(tela);
		tela.CanvasItemDefaultTextureFilter = Viewport.DefaultCanvasItemTextureFilter.Nearest;
		tela.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		tela.RenderTargetClearMode = SubViewport.ClearMode.Always;
		tela.AddChild(new ColorRect { Size = (Vector2)tela.Size, Color = new Color("35495f") });
		var poses = new AnimatedSprite2D[total];
		var tinta = new Rgb(38, 160, 227);
		bool Perto(Color x, Color y) => Math.Abs(C8(x.R) - C8(y.R)) <= Folga && Math.Abs(C8(x.G) - C8(y.G)) <= Folga && Math.Abs(C8(x.B) - C8(y.B)) <= Folga;
		try
		{
			// (2026-12-23, o pedido 481) Duas fontes de tinta: o Kaio pinta por familia, e o Fat Boo ainda pinta a mascara de pele da arte antiga.
			ShaderMaterial Fonte(string raca, int indice)
			{
				var v = new CharacterVisual { Visible = false };
				tela.AddChild(v);
				Parar(v);
				v.Vestir(_cat, new Appearance { Corpo = indice, CorPele = tinta }, raca, "Male");
				return (ShaderMaterial)CamadaDoCorpo(v)!.Material;
			}
			ShaderMaterial porFamilia = Fonte("Kai", 0), porPele = Fonte(FatBoo481.Raca, FatBoo481.Indice);
			var tons = PeleNeutra419.Cores448(porFamilia);
			if (tons == null || PeleNeutra419.Ler(porPele) == null || PeleNeutra419.Cores448(porPele) != null) throw new InvalidOperationException("fontes de tinta");
			int originais = 0, antigasPreservadas = 0, daBaseNova = 0, sobrancelhas = 0;
			for (int i = 0; i < total; i++)
			{
				string caminho = caminhos[i], nome = VisualCatalog.NomeDoArquivo(caminho);
				var f = FolhasPresas.Carregar(caminho) ?? throw new InvalidOperationException(caminho);
				if (f.ResourcePath != caminho || !f.HasAnimation("enrage") || f.GetFrameCount("enrage") != 1
					|| f.GetAnimationLoopMode("enrage") != SpriteFrames.LoopMode.Linear) throw new InvalidOperationException(nome + " sem enrage");
				var q = (AtlasTexture)f.GetFrameTexture("enrage", 0);
				if (q.Region.Size != new Vector2(32, 32)) throw new InvalidOperationException("regiao " + nome);
				if (f.HasMeta("g480"))
				{
					daBaseNova++;
					if (q.Region != Grito481 || ((AtlasTexture)f.GetFrameTexture("superform_south", 0)).Region != Grito481)
						throw new InvalidOperationException("grito de " + nome);
					if (Geracoes480.Sobrancelha(f.GetMeta("g480").AsString()) is { } traco)
					{
						if (!SobrancelhaCerta481(traco, PeleNeutra419.De(caminho)!, q.Atlas)) throw new InvalidOperationException("sobrancelha " + nome);
						sobrancelhas++;
					}
				}
				else if (f.HasAnimation("enrage_original"))
				{
					if (f.GetFrameCount("enrage_original") != 1 || ((AtlasTexture)f.GetFrameTexture("enrage_original", 0)).Region == q.Region)
						throw new InvalidOperationException("estado antigo de " + nome);
					antigasPreservadas++;
				}
				if (Originais465.TryGetValue(nome, out string? referencia))
				{
					using var imagem = Ler419(q.Atlas);
					Conferir(Assinatura465(f, imagem) == referencia, $"E465. paleta {nome}", "todos os quadros anteriores");
					originais++;
				}
				if (!f.HasMeta("g480") && Sobrancelhas.Mascara(caminho) is { } testa && testa.GetSize() != q.Atlas.GetSize())
					throw new InvalidOperationException("sobrancelha " + nome);
				var pos = new Vector2(i % colunas * largura + 2, i / colunas * altura + altura - 33);
				var pose = poses[i] = new AnimatedSprite2D { SpriteFrames = f, Centered = false, Position = pos };
				tela.AddChild(pose);
				pose.Play("enrage");
			}
			// A Demon - Form 1, a Majin - Form 3 e a dourada tinham estado antigo e hoje vestem a base nova: dos seis sobraram tres.
			Conferir(originais == 24 && antigasPreservadas == 3 && daBaseNova == 22 && sobrancelhas == 10,
				"E465. folhas compartilhadas e estados preservados",
				$"{originais} e {antigasPreservadas}, com {daBaseNova} folhas da base nova e {sobrancelhas} sobrancelhas");
			foreach (bool pintar in new[] { false, true })
			{
				if (pintar)
				for (int i = 0; i < total; i++)
				{
					bool nova = poses[i].SpriteFrames.HasMeta("g480");
					var m = (ShaderMaterial)(nova ? porFamilia : porPele).Duplicate();
					PeleNeutra419.Aplicar(m, PeleNeutra419.De(caminhos[i]), null, nova ? tons : null);
					poses[i].Material = m;
				}
				await Quadros(3);
				using var foto = tela.GetTexture().GetImage();
				foto.Convert(Image.Format.Rgba8);
				string modo = pintar ? "tinta" : "natural";
				if (foto.SavePng($"user://enrage465-{modo}.png") != Error.Ok) throw new InvalidOperationException("foto " + modo);
				for (int i = 0; i < total; i++)
				{
					string nome = VisualCatalog.NomeDoArquivo(caminhos[i]);
					var pose = poses[i];
					var q = (AtlasTexture)pose.SpriteFrames.GetFrameTexture("enrage", 0);
					using var mapa = Ler419(PeleNeutra419.De(caminhos[i]) ?? throw new InvalidOperationException("mascara " + nome));
					using var arte = Ler419(q.Atlas);
					if (mapa.GetSize() != arte.GetSize()) throw new InvalidOperationException("grade " + nome);
					var inicio = (Vector2I)q.Region.Position;
					bool nova = pose.SpriteFrames.HasMeta("g480");
					int marcados = 0, olhos = 0, boca = 0, desvios = 0;
					for (int y = 0; y < q.Region.Size.Y; y++)
					for (int x = 0; x < 32; x++)
					{
						Color cor = arte.GetPixel(inicio.X + x, inicio.Y + y), m = mapa.GetPixel(inicio.X + x, inicio.Y + y);
						Color visto = foto.GetPixel((int)pose.Position.X + x, (int)pose.Position.Y + y);
						bool pele = nova ? Casa481(m) == 0 : m.A > 0;
						if (pele) marcados++;
						if (m.A > 0 && (m.R != m.G || m.R != m.B || cor.A < 0.99f)) desvios++;
						if (cor.A < 0.99f) continue;
						if (!nova && x >= 11 && x <= 20 && cor == new Color("fcfdfd")) { olhos++; if (m.A > 0) desvios++; }
						if (!nova && x is 15 or 16 && cor == new Color("ce1a23") && y > 0)
						{
							boca++;
							if (m.A > 0 || arte.GetPixel(inicio.X + x, inicio.Y + y - 1) != new Color("090a13")) desvios++;
						}
						if (!Perto(visto, !pintar || !pele ? cor : nova ? Familia481(m, tinta) : Esperado419(m, tinta))) desvios++;
					}
					int rosto = nova ? RostoErrado481(caminhos[i], arte, mapa, foto, (Vector2I)pose.Position) : 0;
					bool ok = pose.Animation == "enrage" && pose.Frame == 0 && marcados > 0 && rosto == 0 && desvios == 0 && (nova || olhos >= 4 && boca == 2);
					Conferir(ok, $"E465. {nome} {modo}", nova ? $"pele {marcados}, pontos do rosto errados {rosto}, desvios {desvios}"
						: $"pele {marcados}, olhos {olhos}, boca {boca}, desvios {desvios}");
				}
			}
		}
		catch (Exception e) { Conferir(false, "E465. enrage nas bases", e.ToString().ReplaceLineEndings(" ")); }
		finally { tela.Free(); }
	}

	private static Image Ler419(Texture2D textura)
	{
		Image imagem = textura.GetImage();
		if (imagem.IsCompressed()) imagem.Decompress();
		imagem.Convert(Image.Format.Rgba8);
		return imagem;
	}

	private static Color Esperado419(Color cinza, Rgb tinta, float passos = 255f)
	{
		int k = C8(cinza.R);
		float Canal(int c) => (k <= 192 ? c * k / 192f : c + (255 - c) * (k - 192) / passos) / 255f;
		return new Color(Canal(tinta.R), Canal(tinta.G), Canal(tinta.B));
	}

	// (2026-12-18, o pedido 430) Os olhos, a linha e os demais cinzas nao recebem tinta.
	// (2026-12-23, o pedido 481) O roxo e a casa 0 da folha nova, o vermelho a 2, e a cor sem escolha e a da arte. As cinco cores do DMI e o mapa de
	// dois canais (`Janemba-cores.png`) eram da folha antiga, que corpo nenhum veste mais: a conta deles saiu daqui.
	private static Color Janemba481(Color original, Color mapa, Rgb? primaria, Rgb? secundaria) =>
		(Casa481(mapa) switch { 0 => primaria, 2 => secundaria, _ => null }) is { } tinta ? Familia481(mapa, tinta) : original;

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
			// (2026-12-23, o pedido 481) A folha que o corpo veste hoje e o mapa das familias dela.
			using Image mapa = Ler419(PeleNeutra419.De(arquivo)!);
			using Image arte = Ler419(((AtlasTexture)FolhasPresas.Carregar(arquivo)!.GetFrameTexture("default_south", 0)).Atlas);
			if (mapa.GetSize() != new Vector2I(512, 416) || mapa.GetSize() != arte.GetSize()) throw new InvalidOperationException("atlas de Janemba");
			// Pontos do quadro 0, com a casa (-1 = sem tinta) e a luz. A regua independe do shader e do desenho da mascara que o alimenta.
			(int X, int Y, int Casa, int Luz, string Base)[] pontos =
			[
				(16, 7, 0, 192, "a486c8"), (10, 2, 0, 118, "604886"), (16, 13, 2, 192, "da2c2c"), (22, 24, 2, 192, "da2c2c"),
				(10, 9, 2, 131, "a4161e"), (12, 12, 2, 72, "620812"), (10, 19, 3, 192, "d2d2d2"), (11, 20, 3, 128, "8c8c8c"),
				(13, 12, -1, 0, "ffff00"), (14, 12, -1, 0, "000066"), (8, 1, -1, 0, "211327"), (13, 11, -1, 0, "110e19"),
			];
			foreach (var p in pontos)
			{
				Color m = mapa.GetPixel(p.X, p.Y), original = arte.GetPixel(p.X, p.Y);
				if (Casa481(m) != p.Casa || C8(m.R) != p.Luz || C8(m.G) != p.Luz || C8(m.B) != p.Luz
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
					// (2026-12-23, o pedido 481) O parado de frente tem um quadro so, o 0, e o HUD mostra esse mesmo.
					if (q.Region.Size != new Vector2(32, 32) || (j == 0 || espelho) && origem != Vector2I.Zero) Falha($"corte {poses[j]}");
					for (int y = 0; y < 32; y++)
					for (int x = 0; x < 32; x++)
					{
						Color original = arte.GetPixel(origem.X + x, origem.Y + y), m = mapa.GetPixel(origem.X + x, origem.Y + y);
						Color esperado = original.A < 0.5f ? fundo : Janemba481(original, m, caso.A, caso.B);
						Color visto = foto.GetPixel(32 * j + x, 32 * i + y);
						int casa = Casa481(m);
						if (casa == 0 && caso.A != null) roxos++;
						if (casa == 2 && caso.B != null) vermelhos++;
						if (casa is not (0 or 2) && original.A > 0.99f) fixos++;
						if (espelho && casa is 0 or 2) hud++;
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
