#if DEBUG
using System.Threading.Tasks;
using Godot;
using Jandirus.Core.Appearance;
using Jandirus.Core.Forms;
using Jandirus.Core.World;

namespace Jandirus.Client;

// (2026-12-23, o pedido 481) No Super Saiyajin 4 nao ha roupa acima da cintura, e ela volta inteira ao sair -- o dono: *"no ssj4 a roupa acima da
// cintura deve sempre sumir, todas, ao sair da forma elas voltam"*. Lido do pixel, com cada peca do jogo, contra o mesmo corpo sem roupa nenhuma.
public partial class RoboDasGeracoes480
{
	private const string Panos481 = "res://Assets/Sprites/Clothes/";
	// a calca do corpo novo comeca nesta linha do quadro, em pe
	private const int LinhaDaCalca481 = 22;

	private CharacterVisual NaForma481(string? forma, IEnumerable<string> pecas, bool mulher = false, bool jovem = false, string cabelo = "Bald", bool volta = false,
		Action<Appearance>? ajuste = null)
	{
		var v = Boneco481(mulher, jovem, "Saiyan", cabelo: cabelo, ajuste: ap =>
		{
			foreach (string p in pecas) ap.Roupa.Add(new PecaDeRoupa(p));
			ajuste?.Invoke(ap);
		});
		AddChild(v);
		if (forma != null) MudarForma480(v, forma);
		if (volta) MudarForma480(v, "");
		RemoveChild(v);
		return v;
	}

	private static int Diferentes481(Mesa481 mesa, int a, int b, Func<int, int, bool> onde)
	{
		int n = 0;
		for (int y = 0; y < 32; y++)
			for (int x = 0; x < 32; x++)
				if (onde(x, y) && mesa.Ponto(a, x, y) != mesa.Ponto(b, x, y)) n++;
		return n;
	}

	private async Task SemCima481()
	{
		string[] pecas = [.. PaletaRoupa470.Caminhos.Order(StringComparer.Ordinal)];
		byte[] mapa = Geracoes480.Membros(false).Pontos;
		(string Pose, Facing Dir)[] poses =
			[("default", Facing.South), ("default", Facing.North), ("default", Facing.East), ("lkick", Facing.East), ("flight", Facing.West), ("ko", Facing.South)];
		var some = pecas.Where(Geracoes480.PerdeACima).ToArray();
		Provar(pecas.Length >= 226 && pecas.Length - some.Length == 6,
			$"SSJ4 {pecas.Length} pecas, {pecas.Length - some.Length} ficam (4 brincos, a aureola e o scouter)");

		// 1. CADA PECA, EM CADA POSE: nada do lado de cima difere do corpo sem roupa; embaixo sobra o que a lista diz, e so nela.
		foreach (bool defeito in new[] { false, true })
		{
			CharacterVisual.RoupaDeCimaNoSsj4DeTeste = defeito;
			var emCima = new HashSet<string>();
			var embaixo = new HashSet<string>();
			foreach (var (pose, dir) in poses)
			{
				var mesa = new Mesa481(this);
				int Por(IEnumerable<string> roupa)
				{
					var v = NaForma481("ssj4", roupa);
					Em481(v, pose, dir);
					return mesa.Por(v);
				}
				int nu = Por([]);
				int quadro = Quadro481(NaForma481Pose(pose, dir));
				var ids = pecas.Select(p => (Peca: p, Id: Por([p]))).ToArray();
				await mesa.Revelar();
				// em pe a linha da calca responde sozinha; nas outras poses, o mapa do corpo
				bool Cima(int x, int y) => pose == "default" ? y < LinhaDaCalca481 : mapa[((quadro / 16 * 32 + y) * 512 + quadro % 16 * 32 + x) * 3] % 40 == 0;
				foreach (var (peca, id) in ids)
				{
					if (Diferentes481(mesa, nu, id, Cima) > 0) emCima.Add(peca);
					if (Diferentes481(mesa, nu, id, (x, y) => !Cima(x, y)) > 0) embaixo.Add(peca);
				}
				mesa.Fechar();
				await SoltarFiguras481();
			}
			var vazou = some.Where(emCima.Contains).ToArray();
			if (defeito) { Provar(vazou.Length > 150, $"SSJ4 contraprova: com a roupa inteira, {vazou.Length} pecas aparecem acima da cintura"); continue; }
			Provar(vazou.Length == 0, $"SSJ4 {some.Length} pecas sem nada acima da cintura em {poses.Length} poses [{string.Join(", ", vazou.Take(8))}]");
			var sobra = some.Where(p => embaixo.Contains(p) != Geracoes480.SobraEmbaixo(p)).ToArray();
			int inteiras = some.Length - some.Count(Geracoes480.SobraEmbaixo);
			Provar(sobra.Length == 0, $"SSJ4 {inteiras} pecas somem inteiras e as outras continuam da cintura pra baixo [{string.Join(", ", sobra.Take(8))}]");
			var ficou = pecas.Except(some).Where(p => !emCima.Contains(p)).ToArray();
			Provar(ficou.Length == 0, $"SSJ4 o brinco, a aureola e o scouter ficam [{string.Join(", ", ficou)}]");
		}
		CharacterVisual.RoupaDeCimaNoSsj4DeTeste = false;

		// 2. A LISTA E A ARTE CONCORDAM: quem cobre as pernas de frente nao some inteiro. Uma peca nova que ninguem classificou cai aqui.
		{
			var mesa = new Mesa481(this);
			int nu = mesa.Por(NaForma481(null, []));
			var ids = some.Select(p => (Peca: p, Id: mesa.Por(NaForma481(null, [p])))).ToArray();
			await mesa.Revelar();
			bool Perna(int x, int y) => mapa[(y * 512 + x) * 3] % 40 != 0 && mesa.Ponto(nu, x, y).A != 0;
			var esquecidas = ids.Where(i => !Geracoes480.SobraEmbaixo(i.Peca) && Diferentes481(mesa, nu, i.Id, Perna) >= 55).Select(i => i.Peca).ToArray();
			Provar(esquecidas.Length == 0, $"SSJ4 toda peca que cobre as pernas esta na lista [{string.Join(", ", esquecidas)}]");
			mesa.Fechar();
			await SoltarFiguras481();
		}

		// 3. AO SAIR, TUDO VOLTA: a mesma figura de antes, ponto por ponto, no adulto, na mulher e no jovem (que na forma e adulto).
		foreach (var (quem, mulher, jovem) in new[] { ("homem", false, false), ("mulher", true, false), ("jovem", false, true) })
		{
			var mesa = new Mesa481(this);
			var ids = pecas.Select(p => (Peca: p, Antes: mesa.Por(NaForma481(null, [p], mulher, jovem)),
				Volta: mesa.Por(NaForma481("ssj4", [p], mulher, jovem, volta: true)),
				Dentro: mesa.Por(NaForma481("ssj4", [p], mulher, jovem)))).ToArray();
			await mesa.Revelar();
			var tortas = ids.Where(i => Diferentes481(mesa, i.Antes, i.Volta, (_, _) => true) > 0).Select(i => i.Peca).ToArray();
			int naForma = ids.Count(i => Diferentes481(mesa, i.Antes, i.Dentro, (_, _) => true) > 0);
			Provar(tortas.Length == 0 && naForma == ids.Length,
				$"SSJ4 {quem}: {ids.Length} pecas voltam iguais ao sair ({naForma} mudam dentro da forma) [{string.Join(", ", tortas.Take(6))}]");
			mesa.Fechar();
			await SoltarFiguras481();
		}

		// 4. TODA FORMA DE PELO VERMELHO TIRA, E SO ELAS. O traje inteiro, com o que se usa por cima.
		{
			string[] traje = [Panos481 + "Clothes_TurtleSuit.tres", Panos481 + "FlowingCape.tres", Panos481 + "Clothes_Gloves.tres", Panos481 + "Clothes_Boots.tres"];
			var mesa = new Mesa481(this);
			var formas = Catalogo.Todas.Where(d => d.Corpo == CorpoDeForma.Ssj4).Select(d => d.Id)
				.Concat(["ssj1", "ssj2", "ssj3", "ssg", "blue"]).ToArray();
			var ids = formas.Select(f => (Forma: f, Nu: mesa.Por(NaForma481(f, [])), Vestido: mesa.Por(NaForma481(f, traje)))).ToArray();
			await mesa.Revelar();
			foreach (var (forma, nu, vestido) in ids)
			{
				bool pelo = Catalogo.Def(forma)!.Corpo == CorpoDeForma.Ssj4;
				int cima = Diferentes481(mesa, nu, vestido, (_, y) => y < LinhaDaCalca481), baixo = Diferentes481(mesa, nu, vestido, (_, y) => y >= LinhaDaCalca481 + 2);
				Provar((pelo ? cima == 0 : cima > 60) && baixo > 40, $"SSJ4 forma {forma}: {cima} pontos de roupa em cima, {baixo} embaixo");
			}
			Provar(ids.Length == 11, $"SSJ4 {ids.Length} formas olhadas, 6 delas de pelo vermelho");
			mesa.Fechar();
			await SoltarFiguras481();
		}

		// 5. O QUE SE USA: a luva de dreno e o capacete saem (e o cabelo que ele cobria aparece), a bota e o scouter ficam. Fora da forma, o contrario.
		foreach (bool dentro in new[] { true, false })
		{
			var mesa = new Mesa481(this);
			int Com(Action<Appearance>? a) => mesa.Por(NaForma481(dentro ? "ssj4" : null, [], cabelo: "Vegeta", ajuste: a));
			int nu = Com(null), luva = Com(a => a.LuvasDeDreno = true), bota = Com(a => a.BotasDeDreno = true), scouter = Com(a => a.ScouterNoRosto = true),
				capacete = Com(a => a.CapaceteDoRelogio = true), peso = Com(a => a.PesosNoCorpo = Panos481 + "Clothes_Wristband.tres");
			await mesa.Revelar();
			int N(int id) => Diferentes481(mesa, nu, id, (_, _) => true);
			string medida = $"luva {N(luva)}, capacete {N(capacete)}, peso {N(peso)}, bota {N(bota)}, scouter {N(scouter)}";
			Provar((dentro ? N(luva) + N(capacete) + N(peso) == 0 : N(luva) > 4 && N(capacete) > 40 && N(peso) > 4) && N(bota) > 8 && N(scouter) > 3,
				$"SSJ4 {(dentro ? "na forma" : "fora dela")}: {medida}");
			mesa.Fechar();
			await SoltarFiguras481();
		}
	}

	/// <summary>Um corpo sem roupa nesta pose, so pra saber o quadro. Sai da memoria com a mesa.</summary>
	private CharacterVisual NaForma481Pose(string pose, Facing dir)
	{
		var v = NaForma481("ssj4", []);
		Em481(v, pose, dir);
		v.QueueFree();
		return v;
	}
}
#endif
