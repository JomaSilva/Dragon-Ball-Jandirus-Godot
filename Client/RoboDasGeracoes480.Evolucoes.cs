#if DEBUG
using Godot;
using System.Threading.Tasks;
using Jandirus.Core.Appearance;
using Jandirus.Core.Forms;
using Jandirus.Core.Races;
using Jandirus.Core.Social;
using Jandirus.Core.World;

namespace Jandirus.Client;

public partial class RoboDasGeracoes480
{
	private sealed record Amostra480(string Titulo, string Legenda, int Bio = 0, string Corte = "Goku",
		bool Feminina = false, bool Jovem = false, TipoDeFusao? FusaoDe = null, bool Ssj4 = false);

	private static readonly Amostra480[] Bios =
	[
		new("Imperfeito", "Estágio 2", 1), new("Semiperfeito", "Estágio 3", 2), new("Perfeito", "Estágio 4", 3),
		new("Golden Perfect", "Paleta do Perfeito", 4), new("MAX", "Paleta do Perfeito", 5)
	];

	private static readonly Amostra480[] Pelagens =
	[
		new("Masculino", "SSJ4", Ssj4: true),
		new("Feminino", "SSJ4", Feminina: true, Corte:"Bulma Long", Ssj4: true),
		new("Corte Vegeta", "SSJ4", Corte:"Vegeta", Ssj4: true),
		new("Ficha jovem", "Corpo adulto", Jovem: true, Ssj4: true)
	];

	private static readonly Amostra480[] Fusoes =
	[
		new("Dança", "Colete e faixa", FusaoDe:TipoDeFusao.Danca),
		new("Potara", "Brincos e traje", FusaoDe:TipoDeFusao.Potara),
		new("Dança em SSJ4", "Cabelo vermelho", FusaoDe:TipoDeFusao.Danca, Ssj4:true),
		new("Potara em SSJ4", "Cabelo natural", FusaoDe:TipoDeFusao.Potara, Ssj4:true)
	];

	private static void MudarForma480(CharacterVisual v, string forma)
	{
		var d = forma.Length == 0 ? null : Catalogo.Def(forma) ?? throw new InvalidOperationException(forma);
		v.CorpoDaForma(d);
		v.VestirCabeloDaForma(d);
		v.ColadasDaForma(d);
	}

	private CharacterVisual Preparar480(SubViewport tela, Amostra480 e, int x, int y, int escala, bool tinta = false)
	{
		var v = new CharacterVisual { Position = new Vector2(x, y), Scale = Vector2.One * escala, ProcessMode = ProcessModeEnum.Disabled };
		tela.AddChild(v);
		var ap = new Appearance { Cabelo = e.Bio > 0 ? "Bald" : e.Corte, Corpo = Math.Min(e.Bio, 3), Jovem480 = e.Jovem };
		const string pasta = "res://Assets/Sprites/Clothes/";
		if (e.Bio == 0)
		{
			if (e.FusaoDe is { } tipo)
			{
				var traje = new PecaDeRoupa(pasta + (e.Ssj4 ? "Clothes_WarriorPants" : Escola) + ".tres");
				string? especial = Jandirus.Server.GameServer.CaminhoDaPecaDeFusao(_cat, Fusao.PecaDe(tipo));
				ap.Roupa = Fusao.RoupaDaFusao(tipo, [traje], especial);
				ap.Cabelo = Fusao.CabeloDaFusao(e.Corte, "Vegeta");
				Provar(ap.Cabelo == Fusao.EstiloDoVegito && especial != null, "Peças reais da fusão " + e);
			}
			else
			{
				ap.Roupa.Add(new PecaDeRoupa(pasta + (e.Feminina ? Regata : "Clothes_WarriorPants") + ".tres"));
				ap.Roupa.Add(new PecaDeRoupa(pasta + "Clothes_Boots.tres"));
			}
		}
		else if (tinta)
		{
			ap.PintarBio448(e.Bio, 0, new Rgb(59, 212, 244));
			ap.PintarBio448(e.Bio, 1, new Rgb(197, 115, 238));
		}
		v.Vestir(_cat, ap, e.Bio > 0 ? BioAndroids.Raca : "Saiyan", e.Feminina ? "Female" : "Male");
		v.MarcarFusao(e.FusaoDe);
		if (e.Ssj4) v.MostrarRabo(true);
		string forma = e.Bio switch { 4 => "golden_perfect", 5 => "bio_max", _ => e.Ssj4 ? "ssj4" : "" };
		if (forma != "") MudarForma480(v, forma);
		v.SetMotion(Facing.South, false);
		v._Process(0);
		AnimatedSprite2D Camada(string nome) => v.CamadasDeTeste().First(c => c.Nome == nome).Sprite;
		string Id(string nome) => Camada(nome).SpriteFrames.GetMeta("g480", "").AsString();
		if (e.Bio > 0)
		{
			string nome = e.Bio > 3 ? "corpodaforma" : "corpo";
			var c = Camada(nome);
			Provar(c.Visible && Id(nome) == "A" + (138 + e.Bio), "Bio - folha efetiva " + e.Titulo);
			Provar(Silhueta.DaFolha(v.BaseDoPainel.Folha, false).Numero == 107 + Math.Min(e.Bio, 3), "Silhueta " + e);
			if (tinta) Provar(c.Material is ShaderMaterial m && PeleNeutra419.Cores448(m) is { Length: 8 },
				"Cores por região de " + e.Titulo);
		}
		else
		{
			if (e.FusaoDe is { } tipo)
			{
				Provar(Id("roupa0") == Traje(v.Jovem480, tipo == TipoDeFusao.Danca ? "Fusion clothes" : "potara"), "Traje " + e);
				if (tipo == TipoDeFusao.Potara) Provar(Camada("roupa1").Visible, "Traje herdado " + e);
			}
			if (e.Ssj4)
			{
				Provar(!v.Jovem480 && Id("corpo").StartsWith("A") && Id("corpodaforma") == Traje(false, "SSj4_Body")
					&& Camada("corpodaforma").Visible && v.RaboVisivelDeTeste && RaboOriginal480(v)
					&& Camada("rabo").GetIndex() > Camada("roupa0").GetIndex()
					&& Camada("rabo").Material is ShaderMaterial cauda && cauda.GetShaderParameter("tinta_modo").AsInt32() == 5
					&& v.TintaDoRaboDeTeste is { } vermelho && vermelho.IsEqualApprox(new Vector3(.6f,0,0)),
					"Pelagem com uma só cauda " + e);
				if (e.FusaoDe is { } fusao)
					Provar(v.TintaDoCabeloDeTeste is { } cor && (cor.Tinta.LengthSquared() > .001f) == (fusao == TipoDeFusao.Danca),
						"Cor do cabelo SSJ4 " + e);
			}
			string corte = Camada("cabelo").GetMeta("src", "").AsString();
			string nome = !e.Ssj4 ? "Vegito" : e.FusaoDe != null ? "Ssj4Fusao" : e.Feminina ? "Ssj4F" :
				e.Corte == "Vegeta" ? "Ssj4Vegeta" : "Ssj4";
			Provar(corte == Cortes480.Pasta + (v.Jovem480 ? "Jovem/" : "Adulto/") + nome + ".png", $"Encaixe {e} {corte}");
		}
		return v;
	}

	private async Task Prancha480(string codigo, string titulo, string sub, Amostra480[] modelos, bool original = false)
	{
		const int passo = 247;
		int altura = 164 + passo * modelos.Length;
		var tela = Tela(altura);
		try
		{
			Topo(tela, titulo, sub, "GENERATIONS    /    " + codigo[..2]);
			string[] nomes = original ? ["Original", "Nova base", "Perfil", "Costas", "Chute"] : ["Frente", "Perfil", "Costas", "Bloqueio", "Chute"];
			for (int i = 0; i < 5; ++i)
				Texto(tela, 255 + 201 * i, 98, 196, nomes[i], 18, i == 1 && original ? Ouro : Claro);
			for (int r = 0; r < modelos.Length; r++)
			{
				var m = modelos[r];
				int y = 143 + passo * r;
				Caixa(tela, 24, y, 225, passo - 7, "1a344c");
				Caixa(tela, 24, y, 4, passo - 7, Ouro);
				Texto(tela, 40, y + 84, 207, m.Titulo, 20, Claro, true);
				Texto(tela, 41, y + 121, 206, m.Legenda, 16, Azul, true);
				for (int i = 0; i < 5; ++i)
				{
					int x = 255 + 201 * i;
					Caixa(tela, x, y, 196, passo - 7, (i+r)%2==0 ? "516f88" : "455f79");
					Caixa(tela, x + 13, y + 231, 170, 4, "314b63");
					if (original && i == 0)
					{
						var folha = FolhasPresas.Original(BioAndroids.Corpos[m.Bio])!;
						string pose = folha.HasAnimation("default_south") ? "default_south" : "walk_south";
						var tex = folha.GetFrameTexture(pose, 0);
						tela.AddChild(new Sprite2D { Texture = tex, Scale = Vector2.One * 6, Position = new Vector2(x + 98,y + 135) });
						continue;
					}
					var v = Preparar480(tela, m, x + 98, y + 135, 6);
					int k = original && i<4 ? i-1 : i;
					Pose(v, k switch { 0 or 3 => Facing.South, 1 or 4 => Facing.East, _ => Facing.North },
						k == 4 ? "kick" : k == 3 ? "block" : "default", k == 4 ? 1 : 0);
				}
			}
			await Salvar(tela, codigo, true, altura);
		}
		finally { tela.Free(); }
	}

	private async Task ConferirIdades480()
	{
		var formas = Catalogo.Todas.Where(f => f.Corpo == CorpoDeForma.Ssj4).ToArray();
		Provar(formas.Length == 6, "Seis SSJ4");
		var tela = Tela();
		try
		{
			Topo(tela, "SSJ4   /   A transformação de um jovem", "O corpo adulto acompanha a forma. A idade da ficha se mantém.", "GENERATIONS    /    25");
			string[] titulo = ["Antes", "SSJ4", "De volta à base"];
			Amostra480[] grupo = [Pelagens[2], Fusoes[2], Fusoes[3]];
			for (int i=0;i<3;i++)
			{
				int x=212+i*348;
				Texto(tela, x, 96, 330, titulo[i], 20, i==1 ? Ouro : Claro);
				for (int r=0;r<3;r++)
				{
					int y=141+190*r;
					Caixa(tela,x,y,330,182,(r+i)%2==0 ? "516f88" : "455f79");
					if (i==0) Texto(tela,25,y+73,183,r==0 ? "Vegeta" : r==1 ? "Dança" : "Potara",21,Claro,true);
					for (int j=0;j<2;j++)
					{
						var m=grupo[r] with {Jovem=true};
						var v=Preparar480(tela,m,x+80+j*162,y+113,4);
						MudarForma480(v,"");
						string Id(string nome) => v.CamadasDeTeste().First(c=>c.Nome==nome).Sprite.SpriteFrames.GetMeta("g480","").AsString();
						bool Jovem() => v.Jovem480 && Id("corpo").StartsWith("J") && Id("roupa0").StartsWith("Roupas/Jovem/") && RaboOriginal480(v)
							&& v.BaseDoPainel.Folha.StartsWith('J');
						bool Adulto() => !v.Jovem480 && Id("corpo").StartsWith("A") && !Id("roupa0").StartsWith("Roupas/Jovem/") && RaboOriginal480(v)
							&& !v.BaseDoPainel.Folha.StartsWith('J');
						Provar(Jovem(),"Base jovem " + m);
						if (i==1) MudarForma480(v,"ssj4");
						if (i==2) foreach(var d in formas)
						{
							MudarForma480(v,d.Id);
							Provar(Adulto() && v.RaboVisivelDeTeste && v.TintaDoRaboDeTeste is { } t && t.IsEqualApprox(new Vector3(.6f,0,0)), "Forma adulta " + d.Id
								+ " " + m);
							MudarForma480(v,"");
							Provar(Jovem() && v.TintaDoRaboDeTeste is { } b && b.Y>0, "Volta jovem " + d.Id + " " + m);
						}
						Pose(v, j==0?Facing.South:Facing.East, "default",0);
					}
				}
			}
			await Salvar(tela,"25-idade",true);
		}
		finally { tela.Free(); }
	}

	private async Task Evolucoes480()
	{
		await ConferirIdades480();
		await Prancha480("20-bios", "Bio-Androides   /   Do original à nova base",
			"Os três estágios usam as cores do jogo. A primeira coluna mostra o desenho anterior.", Bios[..3], true);
		await Prancha480("21-paletas", "Perfeito   /   Três paletas",
			"Golden e MAX usam a mesma silhueta e os mesmos movimentos do Perfeito.", Bios[2..]);
		await Prancha480("22-ssj4", "Super Saiyajin 4   /   Pelagem e cauda",
			"A pelagem acompanha os braços e a cauda vermelha faz parte da transformação.", Pelagens);
		await Prancha480("23-fusoes", "Fusões   /   Dança e Potara",
			"A Dança veste o colete e a faixa. A Potara conserva a roupa de quem fez o convite.", Fusoes);
		await Prancha480("24-jovens", "Fusões   /   Fichas jovens", "A fusão começa jovem. Em SSJ4, as duas usam a base adulta.",
			[.. Fusoes.Select(m => m with { Jovem=true })]);
		var tela = Tela();
		try
		{
			foreach (var modelo in Bios)
			{
				var v = Preparar480(tela, modelo, -180, -180, 5, true);
				if (modelo.Bio <= 3) continue;
				MudarForma480(v, "");
				Provar(!v.CorpoDaFormaDeTeste && v.FolhaDoCorpoDeTeste == BioAndroids.Corpos[3], "Volta de " + modelo);
			}
			foreach (var modelo in Pelagens.Concat(Fusoes.Where(e => e.Ssj4)))
			{
				var v = Preparar480(tela, modelo, -180, -180, 5);
				MudarForma480(v, "");
				Provar(!v.CorpoDaFormaDeTeste && v.RaboVisivelDeTeste, "Cauda comum ao sair de SSJ4 " + modelo);
			}
		}
		finally { tela.Free(); }
	}
}
#endif