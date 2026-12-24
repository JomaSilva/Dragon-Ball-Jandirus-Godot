#if DEBUG
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Godot;
using Jandirus.Core.Appearance;

namespace Jandirus.Client;

// (2026-12-21, o pedido 480) Testa o carregador do cliente, com as duas idades e as tintas reais.
// (2026-12-22, o pedido 481) Toda folha nova: os corpos e a iris, as roupas nos quatro cortes e os cabelos nos quatro tons. O que chega a tela e
// comparado com a arte aprovada pela impressao digital de cada grupo (`pedido/481/arte/digitais.py`, que pinta as mesmas folhas por fora do jogo).
public partial class RoboAtlas480 : Node
{
	private const string Impressoes = "cabelos=448:b85a014bcb5e corpos=87:9602ae308f1a dominio=448:0dc11efc7d32 iris=87:09df3b98adeb luz=448:be8291fb2620"
		+ " mapas=87:ce5a3e4e344b ouro=448:6b2ab1b71c21 roupas=491:296c9405e3e6 tecidos=491:3563990ca552";

	private int _folhas, _erros;
	private readonly SortedDictionary<string, SortedDictionary<string, string>> _digitais = new(StringComparer.Ordinal);

	private static void Exigir(bool ok, string motivo)
	{
		if (!ok) throw new InvalidOperationException(motivo);
	}

	private void Falha(string oque, Exception e)
	{
		_erros++;
		GD.Print($"[atlas480] FALHA {oque} {e.Message}");
	}

	// O RGB do ponto transparente nao aparece, e por isso nao entra.
	private void Anotar(string grupo, string nome, Texture2D? textura, Vector2I tamanho)
	{
		Exigir(textura != null, "sem textura em " + grupo);
		using var img = textura!.GetImage();
		Exigir(img.GetSize() == tamanho, $"{grupo} com {img.GetSize()}");
		if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
		byte[] dados = img.GetData();
		var px = MemoryMarshal.Cast<byte, uint>(dados.AsSpan());
		bool algum = false;
		for (int i = 0; i < px.Length; i++)
		{
			if (px[i] >> 24 == 0) px[i] = 0;
			else algum = true;
		}
		Exigir(algum || grupo == "iris", "folha vazia em " + grupo);
		if (!_digitais.TryGetValue(grupo, out var folhas)) _digitais[grupo] = folhas = new(StringComparer.Ordinal);
		folhas.Add(nome, Convert.ToHexString(MD5.HashData(dados)).ToLowerInvariant());
		_folhas++;
	}

	private static Texture2D Quadros(SpriteFrames? f, int altura = 32)
	{
		Exigir(f != null, "sem folha");
		var lidos = new bool[193];
		var atlas = ((AtlasTexture)f!.GetFrameTexture("enrage", 0)).Atlas;
		foreach (var (nome, pares) in Geracoes480.Poses)
		{
			using var anim = new StringName(nome);
			Exigir(f.HasAnimation(anim) && f.GetFrameCount(anim) == pares.Length, nome);
			for (int i = 0; i < pares.Length; i++)
			{
				int k = (int)pares[i][0];
				var q = (AtlasTexture)f.GetFrameTexture(anim, i);
				Exigir(q.Atlas == atlas && q.Region == new Rect2(k % 16 * 32, k / 16 * altura, 32, altura), nome + " " + k);
				Exigir(Math.Abs(f.GetFrameDuration(anim, i) - Math.Max(0.1, pares[i][1])) < 0.001, nome);
				lidos[k] = true;
			}
		}
		Exigir(lidos.All(b => b), "faltou um quadro");
		Exigir(f.GetFrameTexture("enrage", 0) == f.GetFrameTexture("superform_south", 0), "pose de furia");
		return atlas;
	}

	// Quanto custa montar cada folha na thread principal, sem ninguem ter adiantado: e o que o `Adiantar` tira do quadro.
	private readonly SortedDictionary<string, (int N, double Ms)> _tempos = new(StringComparer.Ordinal);
	private T Cronometrar<T>(string grupo, Func<T> montar)
	{
		double antes = FolhasPresas.EsperaDeTeste;
		T saida = montar();
		var (n, ms) = _tempos.GetValueOrDefault(grupo);
		_tempos[grupo] = (n + 1, ms + FolhasPresas.EsperaDeTeste - antes);
		return saida;
	}

	private void Corpo(string id, string caminho, bool jovem)
	{
		var tamanho = new Vector2I(512, 416);
		var f = Cronometrar("corpo", () => Geracoes480.Obter(caminho, jovem));
		Exigir(f?.GetMeta("g480", "").AsString() == id && f.ResourcePath == caminho, "folha trocada");
		Anotar("corpos", id, Quadros(f), tamanho);
		Anotar("iris", id, Quadros(Geracoes480.Obter("res://Assets/Sprites/Clothes/Eyes_Black.tres", jovem, id)), tamanho);
		Anotar("mapas", id, Cronometrar("mapa", () => Geracoes480.Mascara(caminho, jovem)), tamanho);
	}

	private void Peca(string caminho, bool jovem, bool feminina, bool bulk)
	{
		var tamanho = new Vector2I(512, 416);
		var f = Cronometrar("roupa", () => Geracoes480.Obter(caminho, jovem, null, feminina, bulk));
		string png = f?.GetMeta("g480", "").AsString() ?? "";
		Anotar("roupas", png, Quadros(f), tamanho);
		Anotar("tecidos", png, AtlasDeRoupa470.Mascara(caminho, jovem, true, feminina, bulk), tamanho);
	}

	private void Cabelo(string nome)
	{
		string caminho = Cortes480.Pasta + nome + ".png";
		bool antigo = nome.StartsWith("Corpo antigo/", StringComparison.Ordinal);
		var tamanho = antigo ? new Vector2I(256, 80) : new Vector2I(512, 520);
		foreach (var (plano, grupo) in new[] { (Cabelos480.Plano.Arte, "cabelos"), (Cabelos480.Plano.Ouro, "ouro"), (Cabelos480.Plano.Dominio, "dominio") })
		{
			var f = Cronometrar("cabelo", () => Cabelos480.Folha(caminho, plano));
			Exigir(f?.HasAnimation("walk_south") == true && f.HasAnimation(antigo ? "ko" : "ko_south"), "poses do corte");
			Anotar(grupo, nome, antigo ? ((AtlasTexture)f!.GetFrameTexture("walk_south", 0)).Atlas : Quadros(f, 40), tamanho);
		}
		Exigir(Cabelos480.CorDaArte(caminho) != null, "tom da sobrancelha");
		if (Cabelos480.Mascara(caminho) is { } luz) Anotar("luz", nome, luz, tamanho);
	}

	public override async void _Ready()
	{
		try
		{
			int n = 0;
			async System.Threading.Tasks.Task Folego()
			{
				if (++n % 15 != 0) return;
				Geracoes480.LiberarAmostras();
				GC.Collect();
				await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			}
			// (2026-12-23, o pedido 481) Quem pede o corpo antes da hora leva a sobrancelha junto. O jovem roda com o defeito ligado e tem de faltar.
			const string homem = "res://Assets/Sprites/Character Icons/BaseWhiteMale.tres";
			foreach (bool defeito in new[] { true, false })
			{
				Geracoes480.SobrancelhaForaDoPedidoDeTeste = defeito;
				Geracoes480.Adiantar(homem, defeito);
				Geracoes480.SobrancelhaForaDoPedidoDeTeste = false;
				bool pedida = Geracoes480.SobrancelhaPedidaDeTeste(PaletaCorpo481.Da(homem, defeito)!.Id);
				if (pedida == defeito) Falha("sobrancelha no pedido do corpo", new InvalidOperationException($"defeito {defeito}, pedida {pedida}"));
				else GD.Print($"[atlas480] OK sobrancelha no pedido do corpo: defeito {defeito}, pedida {pedida}");
			}
			foreach (string caminho in PaletaCorpo481.Caminhos)
				foreach (bool jovem in new[] { false, true })
				{
					if (jovem && !PaletaCorpo481.TemJovem(caminho)) continue;
					string id = PaletaCorpo481.Da(caminho, jovem)!.Id;
					try { Corpo(id, caminho, jovem); }
					catch (Exception e) { Falha(id, e); }
					await Folego();
				}
			foreach (bool jovem in new[] { false, true })
				foreach (var (caminho, id) in new[] { (CorposDeForma.MusculosoClaro, "Musculo"), (CorposDeForma.MusculosoMoreno, "Musculo43"),
					(CorposDeForma.MusculosoNegro, "Musculo39") })
					try { Corpo((jovem ? "J" : "A") + id, caminho, jovem); }
					catch (Exception e) { Falha(id, e); }
			foreach (string caminho in PaletaRoupa470.Caminhos)
			{
				foreach (bool jovem in new[] { false, true })
					foreach (bool bulk in new[] { false, true })
					{
						if (bulk && !Geracoes480.PecaDoBulk(caminho)) continue;
						try { Peca(caminho, jovem, false, bulk); }
						catch (Exception e) { Falha(caminho + (jovem ? " jovem" : "") + (bulk ? " musculoso" : ""), e); }
					}
				await Folego();
			}
			Peca(Geracoes480.Regata, false, true, false);
			foreach (string nome in Cabelos480.Nomes.Concat(Cortes480.Arquivos.SelectMany(c => new[] { c, c + "_SSj", c + "_SSj2" })
				.Where(c => Cabelos480.Nomes.Contains("Adulto/" + c)).Select(c => "Corpo antigo/" + c)))
			{
				try { Cabelo(nome); }
				catch (Exception e) { Falha(nome, e); }
				await Folego();
			}
		}
		catch (Exception e) { Falha("", e); }
		string agora = string.Join(' ', _digitais.Select(g => g.Key + "=" + g.Value.Count + ":"
			+ Convert.ToHexString(MD5.HashData(System.Text.Encoding.ASCII.GetBytes(string.Concat(g.Value.Values)))).ToLowerInvariant()[..12]));
		GD.Print("[atlas480] " + agora);
		string pasta = OS.GetUserDataDir() + "/atlas480.txt";
		System.IO.File.WriteAllLines(pasta, _digitais.SelectMany(g => g.Value.Select(f => $"{g.Key}\t{f.Key}\t{f.Value}")));
		if (Impressoes != agora) Falha("a arte que chega a tela nao e a aprovada. Esperado " + Impressoes, new InvalidOperationException(pasta));
		foreach (var (grupo, (n, ms)) in _tempos) GD.Print($"[atlas480] TEMPO {grupo}: {ms / n:0.0} ms por folha montada na hora ({n} folhas)");
		GD.Print($"[atlas480] ===== {_folhas} OK, {_erros} FALHA(S) =====");
		GetTree().Quit(_erros == 0 ? 0 : 1);
	}
}
#endif
