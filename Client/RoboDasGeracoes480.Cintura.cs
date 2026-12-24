#if DEBUG
using Godot;
using System.Threading.Tasks;
using Jandirus.Core.World;

namespace Jandirus.Client;

public partial class RoboDasGeracoes480
{
	private CharacterVisual MontarRevisao480(SubViewport tela, int i, int x, int y, int zoom)
	{
		if (i < 2) return Vestir(tela, new Modelo("Base", "Vegeta", Regata, "Saiyan", Jovem:i==1, Cauda:true),x,y,zoom);
		if (i>=12) return Preparar480(tela,Fusoes[i-12],x,y,zoom);
		if (i>=6)
		{
			var modelo = Fusoes[(i-6)%2] with { Jovem=true };
			var fusao = Preparar480(tela,modelo,x,y,zoom);
			MudarForma480(fusao,"ssj"+(1+(i-6)/2));
			return fusao;
		}
		return Preparar480(tela, i switch {
			2 => Pelagens[2], 3 => Fusoes[0] with { Jovem = true }, 4 => Fusoes[1] with { Jovem = true }, _ => Pelagens[1]
		}, x,y,zoom);
	}

	// (2026-12-22, o pedido 480) solta as figuras das paginas anteriores (193 em cada) antes da proxima: a placa enchia e a ultima foto saia preta
	private async Task SoltarFiguras481()
	{
		GC.Collect(); GC.WaitForPendingFinalizers();
		for (int e = 0; e < 4; e++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
	}

	private async Task RevisarCintura480()
	{
		string[] nomes = ["Base adulta", "Base jovem", "SSJ4", "Dança jovem", "Potara jovem", "SSJ4 feminino",
			"Dança jovem em SSJ1","Potara jovem em SSJ1","Dança jovem em SSJ2","Potara jovem em SSJ2",
			"Dança jovem em SSJ3","Potara jovem em SSJ3", "Dança adulta", "Potara adulta", "Dança em SSJ4", "Potara em SSJ4"];
		var poses = new (Facing Dir,string Estado,int Fase)[194];
		foreach (var (nome, pares) in Geracoes480.Poses)
		{
			int corte = nome.LastIndexOf('_');
			var dir = corte == -1 ? Facing.South : Enum.Parse<Facing>(nome[(corte+1)..], true);
			for (int j=0;j<pares.Length;j++)
			{
				int q = nome=="enrage" ? 193 : (int)pares[j][0];
				if (poses[q].Estado == null)
					poses[q] = (dir, corte == -1 ? nome : nome[..corte], j);
			}
		}
		void Conferir(CharacterVisual v,int indice, int modelo)
		{
			var (dir,estado,fase) = poses[indice];
			Pose(v, dir, estado, fase);
			var pilha = v.CamadasDeTeste();
			var c = pilha.First(c => c.Nome == "corpo").Sprite;
			var t = (AtlasTexture)c.SpriteFrames.GetFrameTexture(c.Animation,c.Frame);
			int atual = (int)t.Region.Position.Y/32*16 + (int)t.Region.Position.X/32;
			string rotulo = nomes[modelo]+" "+indice;
			Provar(atual == (indice==193 ? 97 : CelulaDoSaiyajin(indice,v.Jovem480)), "Quadro " + rotulo);
			if (modelo is 3 or 4 or >= 6)
			{
				bool potara = modelo == 4 || (modelo >= 6 && modelo % 2 == 1);
				void VerPeca(string camada, string nome)
				{
					var roupa = pilha.Single(par => par.Nome == camada).Sprite;
					Provar(roupa.SpriteFrames.GetMeta("g480", "").AsString() == Traje(modelo < 12, nome) &&
						roupa.Animation == c.Animation && roupa.Frame == c.Frame &&
						roupa.SpriteFrames.GetFrameTexture(roupa.Animation, roupa.Frame) is AtlasTexture peca &&
						peca.Region == t.Region, "Roupa e corpo na mesma celula " + rotulo + " " + camada);
				}
				VerPeca("roupa0", potara ? "potara" : "Fusion clothes");
				if (potara) VerPeca("roupa1", modelo == 15 ? "Clothes_WarriorPants" : Escola);
			}
			if (modelo is 3 or 4 or (>= 6 and <= 13))
			{
				var cabelo = pilha.First(c => c.Nome=="cabelo").Sprite;
				var nome = modelo switch { 6 or 7 => "Vegito_SSj", 8 or 9 => "Vegito_SSj2", 10 or 11 => "Goku_SSj3", _ => "Vegito" };
				Provar(cabelo.Visible && cabelo.GetMeta("src","").AsString() == Jandirus.Core.Appearance.Cortes480.Pasta+(modelo>=12?"Adulto/":"Jovem/")+nome+".png" &&
					cabelo.Frame == fase && cabelo.Animation == c.Animation, "Corte jovem " + rotulo);
			}
			else
			{
				var r = pilha.Single(c => c.Nome=="rabo").Sprite;
				var frente = new List<CharacterVisual.CamadaDeFrente>();
				v.PilhaDeFrente(frente);
				Provar(frente.Count(c => c.FrenteCauda!=null && c.Deslocamento == Geracoes480.CinturaFrontal(v.Jovem480))==1,
					"Retrato com cauda no repouso " + rotulo);
				Provar(Geracoes480.EncaixeDaCauda(c,r,v.Jovem480,out var pos) && pos==r.Offset && r.FlipH==Geracoes480.EspelharCauda(v.Jovem480,atual), "Encaixe "
					+ rotulo);
				if (estado=="train")
					Provar(r.Frame == (fase<3?0:1), "Compasso Tail.tres " + rotulo);
			}
		}

		// Posição do rabo em seis personagens vestidos pelo cliente, sem trocar a folha da peça.
		string[] rotulosCauda = ["Adulto", "Adulta", "Menino", "Menina", "SSJ4 masc.", "SSJ4 fem."];
		void AmostraCauda(SubViewport alvo, int linha, int quadro, int x, int y, int zoom, bool isolar = false)
		{
			bool mulher = (linha & 1) != 0, jovem = linha is 2 or 3;
			var mod = new Modelo(rotulosCauda[linha], mulher ? "Bulma Long" : "Vegeta", Regata, "Saiyan", Mulher:mulher, Jovem:jovem, Cauda:true);
			var v = Vestir(alvo,mod,x,y,zoom);
			if(linha >= 4) MudarForma480(v, "ssj4");
			var (dir, estado, fase) = poses[quadro];
			Pose(v,dir,estado,fase);
			var camadas = v.CamadasDeTeste();
			var c = camadas.Single(t => t.Nome=="corpo").Sprite;
			var r = camadas.Single(t => t.Nome=="rabo").Sprite;
			var reg = ((AtlasTexture)c.SpriteFrames.GetFrameTexture(c.Animation,c.Frame)).Region;
			string caso = rotulosCauda[linha]+" / "+quadro;
			Provar((int)reg.Position.X/32 + (int)reg.Position.Y/32*16 == CelulaDoSaiyajin(quadro,jovem) && v.Jovem480==jovem && r.Visible && RaboOriginal480(v),
				"Corpo e cauda " + caso);
			Provar(Geracoes480.EncaixeDaCauda(c,r,jovem,out var xy) && xy==r.Offset, "Raiz real "+caso);
			if (isolar) foreach (var (camada,spr) in camadas) if (camada!="rabo") spr.Visible=false;
		}
		// Compara o MESMO ator antes, durante e depois da esquiva. O encaixe
		// isolado pode passar mesmo se o personagem virar ao entrar na pose.
		var continuidade = Tela();
		try
		{
			for(int linha=0; linha<6; linha++)
			{
				var v=Vestir(continuidade,new Modelo(rotulosCauda[linha],linha%2==0?"Vegeta":"Bulma Long",Regata,
					linha==2?"Halfbreed":"Saiyan",Mulher:linha%2==1,Jovem:linha is 2 or 3 or 5,Cauda:true),320,340,3);
				if(linha>=4) MudarForma480(v,"ssj4");
				foreach (Facing direcao in new[]{Facing.East,Facing.West,Facing.South,Facing.North})
				{
					foreach (string etapa in new[]{"default","walk","train","block","flight","dodge","charge","blast","kb","held","default"})
					{
						var seq=Geracoes480.Poses[etapa+"_"+MoveRules.FacingSuffix(direcao)];
						for(int q=0;q<seq.Length;q++)
						{
							Pose(v,direcao,etapa,q);
							var r=v.CamadasDeTeste().Single(t=>t.Nome=="rabo").Sprite;
							string rotulo=$"{linha} {direcao} {etapa} {q}";
							bool paraDireita = direcao==Facing.West || (direcao==Facing.North && etapa=="train");
							Provar(r.Visible && r.FlipH==paraDireita && v.FacingDesenhadoDeTeste==direcao, "Continuidade da cauda "+rotulo);
							Provar(v.Jovem480==(linha is 2 or 3) && RaboOriginal480(v), "Idade em movimento "+rotulo);
						}
					}
				}
			}
		}
		finally {continuidade.Free();}
		foreach(bool emAcao in new[]{false,true})
		{
			const int alt = 1350;
			var vis = Tela(alt);
			try
			{
				Topo(vis,"Cauda Saiyajin   /   "+(emAcao ? "Em movimento" : "Posição na cintura"),
					"A mesma cauda do jogo em seis personagens. O SSJ4 usa o corpo adulto e a cor da pelagem.", "GENERATIONS");
				int[] quadros = emAcao ? [5, 35, 106, 28, 74] : [0, 1, 2, 3, 122];
				string[] legendas = emAcao ? ["Passo", "Treino", "Soco", "Voo", "Nocaute"] : ["Frente", "Costas", "Perfil direito", "Perfil esquerdo", "Chute"];
				for (int col=0;col<quadros.Length;col++)
				{
					int x = 164+col*220;
					Texto(vis,x,91,216,legendas[col],18,Claro);
					for(int row=0;row<6;row++)
					{
						int y = 134+row*201;
						if(col==0) Texto(vis,20,y+79,140,rotulosCauda[row],18,Ouro,true);
						Caixa(vis,x,y,216,197,(row+col)%2==0?"516f88":"455f79");
						AmostraCauda(vis,row,quadros[col],x+108,y+112,5);
					}
				}
				await Salvar(vis,emAcao ? "rabo-acao" : "rabo-perfis",true,alt);
			}
			finally {vis.Free();}
		}
		for(int linha=0;linha<6;linha++)
		{
			const int alturaRabo = 440;
			var folha = Tela(alturaRabo);
			try
			{
				Caixa(folha,0,0,1280,alturaRabo,"516f88",-98);
				for(int k=0;k<193;k++)
					AmostraCauda(folha,linha,k,32+k%20*64,24+k/20*44,1);
				await Salvar(folha,"rabo-modelo-"+linha,true,alturaRabo);
			}
			finally {folha.Free();}
		}

		// Cada quadro e composto pelo CharacterVisual. A ultima posicao compara o alias de furia.
		for (int i=0;i<nomes.Length;i++)
		{
			const int h = 2590;
			await SoltarFiguras481();
			var tela = Tela(h);
			try
			{
				Topo(tela, nomes[i]+"   /   Revisão de poses", "193 quadros da folha e a pose de fúria. Os números começam em zero.", "GENERATIONS    /    "+(27+i));
				for (int n=0;n<194;n++)
				{
					int x = 20 + (n%10)*124, y = 99+(n/10)*124;
					Caixa(tela,x,y,122,122,((n%10+n/10)%2)==0 ? "4e6c85":"415c77");
					Texto(tela,x,y-6,122,n==193?"Fúria":n.ToString("000"),13,Claro);
					Conferir(MontarRevisao480(tela,i,x+61,y+71,3),n,i);
				}
				await Salvar(tela,$"{27+i}-quadros",true,h);
			}
			finally { tela.Free(); }
		}
		// Isola a cauda ja composta pelo proprio shader, com a mesma pose e o mesmo
		// recorte da mao. Margem lateral para detectar pontas fora da celula do corpo.
		foreach (int m in new[] {0,1,2,5})
		{
			const int h = 320;
			await SoltarFiguras481();
			var recortes = Tela(h);
			try
			{
				for (int k = 0; k < 193; k++)
				{
					var v = MontarRevisao480(recortes, m, 32 + (k%20)*64, 16 + (k/20)*32, 1);
					Conferir(v,k,m);
					foreach(var (camada, vSprite) in v.CamadasDeTeste())
						if (camada != "rabo") vSprite.Visible=false;
				}
				await Salvar(recortes, $"cauda-real-{m}",true,h);
			}
			finally { recortes.Free(); }
		}
		var formas = Tela(1155);
		try
		{
			Topo(formas,"Fusões jovens   /   Transformações","Cabelo e traje da Dança e da Potara nas poses que mudam a orientação da cabeça.", "GENERATIONS    /    43");
			string[] rotulos = ["Frente","Perfil","Costas","Recuo","Esquiva","Voo"];
			int[] quadros = [0,3,1,20,150,28];
			for(int r=0;r<6;r++)
			{
				Texto(formas,206+174*r,94,171,rotulos[r],18,Claro);
				Texto(formas,22,195+167*r,181,nomes[r+6].Replace(" jovem em ","   /   "),16,Ouro,true);
				for(int i=0;i<6;i++)
				{
					int x = 206+174*i, y=135+167*r;
					Caixa(formas,x,y,171,163,((i+r)%2)==0?"516f88":"455f79");
					Conferir(MontarRevisao480(formas,r+6,x+85,y+97,4),quadros[i],r+6);
				}
			}
			await Salvar(formas,"43-cortes",true,1155);
		}
		finally { formas.Free(); }
		(string Id, string Nome)[] formasDeFrente =
		[
			("", "Base"), ("ssj1", "SSJ1"), ("grade2", "Grade 2"), ("grade3", "Grade 3"),
			("ssj2", "SSJ2"), ("ssj3", "SSJ3"), ("ssj4", "SSJ4"), ("ssj4_full_power", "SSJ4 Full Power"),
			("ssj4_limit_breaker", "SSJ4 Limit Breaker"), ("legendary", "Lendário"), ("ssg", "God"),
			("blue", "Blue"), ("blue_evolution", "Blue Evolution"), ("rose", "Rosé"), ("beast", "Beast"),
			("ultra_ego", "Ego Superior"), ("ui_perfected", "Instinto Superior"), ("ssj4", "SSJ4 feminino")
		];
		foreach(bool jovem in new[] {false,true})
		{
			const int h=980;
			var tela = Tela(h);
			try
			{
				Topo(tela, "Cauda de frente   /   Ficha " + (jovem ? "jovem" : "adulta"),
					"A cauda passa atrás da mão e reaparece entre o punho e a cintura. O SSJ4 usa o corpo adulto.", "GENERATIONS    /    "+(jovem?46:45));
				for(int i=0;i<formasDeFrente.Length;i++)
				{
					var (id, nome) = formasDeFrente[i];
					int x=18+i%6*208, y=104+i/6*288;
					Caixa(tela,x,y,204,280,(i+i/6)%2==0?"516f88":"455f79");
					Caixa(tela,x,y+240,204,40,"1c354f");
					Texto(tela,x,y+241,204,nome,17,Claro);
					var v = Vestir(tela,new Modelo(nome,"Vegeta",Regata,"Saiyan",Jovem:jovem, Mulher:i==17,Cauda:true),x+96,y+136,6);
					if (id!="") MudarForma480(v,id);
					Pose(v,Facing.South,"default",0);
					if (id=="grade2") Provar(v.CorpoBaseVisivelDeTeste && !v.CamadasDeTeste().Any(t => t.Nome=="corpodaforma"),"Grade 2 usa o mesmo corpo do SSJ");
					if (id is "grade3" or "legendary")
					{
						var musculo = v.CamadasDeTeste().Single(t => t.Nome=="corpodaforma").Sprite;
						Provar(!v.CorpoBaseVisivelDeTeste && musculo.Visible && musculo.SpriteFrames.GetMeta("g480","").AsString()==(jovem?"J":"A")+"Musculo",
							"Molde do braço " + id + " jovem=" + jovem);
					}
					Provar(RaboOriginal480(v) && v.RaboVisivelDeTeste && v.Jovem480==(jovem && !id.StartsWith("ssj4")),
						"Folha e idade da cauda " + nome + " jovem=" + jovem);
				}
				await Salvar(tela, jovem?"46-cauda":"45-cauda",true,h);
			}
			finally { tela.Free(); }
		}
		const int alturaSalto = 1252;
		var saltos = Tela(alturaSalto);
		try
		{
			Topo(saltos,"Salto de costas   /   Encaixe na nuca", "O voo usa a mesma posição da cabeça. As três fases do salto ficam ao lado para comparação.",
				"GENERATIONS    /    47");
			string[] titulos = ["Voo", "Salto 1", "Salto 2", "Salto 3", "Perfil direito", "Perfil esquerdo"];
			int[] modelos = [0,1,3,4,12,13,2,14];
			int[] quadros = [26,156,157,158,159,162];
			for(int i=0;i<6;i++)
			{
				Texto(saltos,202+176*i,94,172,titulos[i],18,Claro);
				for(int k=0;k<modelos.Length;k++)
				{
					int x=202+176*i, y=135+138*k, m=modelos[k];
					if(i==0) Texto(saltos,20,y+49,180,nomes[m],18,Ouro,true);
					Caixa(saltos,x,y,172,134,((i+k)%2==0)?"516f88":"455f79");
					Conferir(MontarRevisao480(saltos,m,x+86,y+80,4),quadros[i],m);
				}
			}
			await Salvar(saltos,"47-saltos",true,alturaSalto);
		}
		finally { saltos.Free(); }
		var olhos = Tela(1034);
		try
		{
			Topo(olhos,"Olhos e cauda   /   Super Saiyajin", "De frente e de perfil. O Grade 2 mantém o corpo normal. O Grade 3 e o Lendário usam o Bulk.",
				"GENERATIONS    /    48");
			string[] ids = ["", "ssj1", "ssj1", "grade2", "grade3", "legendary"];
			string[] rotulos = ["Base","SSJ1","SSJ1 dominado","Grade 2","Grade 3","Lendário"];
			for (int i=0; i<ids.Length;i++)
			{
				int x=18+i*208;
				Texto(olhos,x,92,204,rotulos[i],17,Ouro);
				for(int k=0;k<4;k++)
				{
					int y=132+k*223;
					Caixa(olhos,x,y,204,219,(i+k)%2==0?"516f88":"455f79");
					var v=Vestir(olhos,new Modelo(rotulos[i],"Vegeta",Regata,"Saiyan",Jovem:k<2,Cauda:true),x+96,y+119,6);
					if (i==2) v.MarcarFormaDominada(true);
					if(i>0) MudarForma480(v,ids[i]);
					Pose(v,k%2==0?Facing.South:Facing.East,"default",0);
					if (i is 1 or 2 or 3 or 4)
						Provar(v.TintaDoRaboDeTeste is { } tinta && tinta.IsEqualApprox(i==2 ? new Vector3(218,218,38)/255f : Cabelos449.OuroDaCauda480),
							"Cor da cauda " + rotulos[i] + " vista " + k);
				}
			}
			await Salvar(olhos,"48-olhos",true,1034);
		}
		finally { olhos.Free(); }
		await Rev6Perfis480(poses);
		await RevisarFusoes480(poses);
		var mangas = Tela(1155);
		try
		{
			Topo(mangas,"Corpo Bulk   /   Encaixe dos trajes","Grade 3 nas quatro primeiras linhas. A Potara usa a roupa herdada e o brinco por cima.",
				"GENERATIONS    /    49");
			string[] rotulos = ["Frente", "Perfil", "Costas", "Treino", "Chute", "Salto"];
			string[] trajesBulk = ["Armadura jovem", "Armadura adulta", "Tartaruga jovem", "Tartaruga adulta", "Potara jovem", "Potara adulta"];
			int[] quadros = [0, 3, 1, 46, 122, 156];
			for (int i = 0; i < 6; i++)
			{
				int x = 202 + 176*i;
				Texto(mangas,x,94,172,rotulos[i],18,Claro);
				for (int k = 0; k < 6; k++)
				{
					bool jovem = k%2 == 0;
					int y = 135 + 167*k;
					if (i == 0) Texto(mangas,20,y+66,180,trajesBulk[k],16,Ouro,true);
					Caixa(mangas,x,y,172,163,((i+k)%2)==0?"516f88":"455f79");
					var v = k < 4
						? Vestir(mangas,new Modelo("Bulk","Vegeta",k<2?Armadura:Escola,"Saiyan",Jovem:jovem,Cauda:true),x+86,y+93,4)
						: MontarRevisao480(mangas,jovem?4:13,x+86,y+93,4);
					var (dir,estado,fase) = poses[quadros[i]];
					string roupa = k >= 4 ? "roupa1" : "roupa0";
					string Folha() => v.CamadasDeTeste().Single(t=>t.Nome==roupa).Sprite.SpriteFrames.GetMeta("g480","").AsString();
					string normal = Folha();
					foreach (string id in new[] {"grade3", "grade2", k>=4 ? "legendary" : "grade3"})
					{
						MudarForma480(v,id);
						Pose(v,dir,estado,fase);
						string esperado = id=="grade2" ? normal : Traje(jovem, normal[(normal.LastIndexOf('/') + 1)..], true);
						Provar(Folha()==esperado, $"Manga {trajesBulk[k]} {id} {i} ({Folha()} / {esperado})");
					}
				}
			}
			await Salvar(mangas,"49-bulk",true,1155);
		}
		finally { mangas.Free(); }
		var trajes = Tela(1155);
		try
		{
			Topo(trajes, "Trajes das fusões", "As duas idades nas mesmas ações. A última dupla mostra a pelagem e a cauda por cima das roupas.",
				"GENERATIONS    /    44");
			string[] rotulos = ["Frente","Costas","Treino","Defesa","Chute","Salto"];
			int[] modelos = [3,12,4,13,14,15];
			int[] quadros = [0,1,32,0,122,156];
			quadros[3] = Array.FindIndex(poses, p => p.Estado == "block" && p.Dir == Facing.South);
			for(int i=0;i<6;i++)
			{
				Texto(trajes,202+176*i,94,172,rotulos[i],18,Claro);
				for(int k=0;k<6;k++)
				{
					int x=202+176*i, y=135+167*k, m=modelos[k];
					if(i==0) Texto(trajes,20,y+66,180,nomes[m],18,Ouro,true);
					Caixa(trajes,x,y,172,163,((i+k)%2)==0?"516f88":"455f79");
					Conferir(MontarRevisao480(trajes,m,x+86,y+93,4),quadros[i],m);
				}
			}
			await Salvar(trajes,"44-trajes",true,1155);
		}
		finally { trajes.Free(); }
		var painel = Tela(1155);
		try
		{
			Topo(painel,"Cintura e cabelo   /   Seis poses","A cauda usa a folha original. As fusões jovens aparecem com os trajes da Dança e da Potara.",
				"GENERATIONS    /    26");
			string[] rotulos = ["Frente","Perfil","Costas","Treino","Esquiva","Chute"];
			int[] quadros = [0,2,1,37,149,122];
			for(int k=0;k<6;k++)
			{
				Texto(painel,185+178*k,94,174,rotulos[k],18,Claro);
				Texto(painel,24,195+167*k,161,nomes[k],18,Ouro,true);
				for(int i=0;i<6;i++)
				{
					int x = 185+178*i, y=135+167*k;
					Caixa(painel,x,y,174,163,((i+k)%2)==0?"516f88":"455f79");
					Conferir(MontarRevisao480(painel,k,x+87,y+93,4),quadros[i],k);
				}
			}
			await Salvar(painel,"26-encaixe",true,1155);
		}
		finally { painel.Free(); }
	}
}
#endif
