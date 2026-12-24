#if DEBUG
using Godot;
using System.Threading.Tasks;
using Jandirus.Core.Forms;
using Jandirus.Core.World;

namespace Jandirus.Client;

public partial class RoboDasGeracoes480
{
	private static readonly (string Id, string Nome, string Cabelo)[] EstilosFusao480 =
	[
		("","Base","Vegito"), ("ssj1","SSJ1","Vegito_SSj"), ("dominado","SSJ1 dominado","Vegito_SSj"),
		("grade2","Grade 2","Vegito_SSj2"), ("grade3","Grade 3","Vegito_SSj2"), ("ssj2","SSJ2","Vegito_SSj2"),
		("ssj3","SSJ3","Goku_SSj3"), ("future_ssj","SSJ do futuro","Vegito_SSj"),
		("c_type","Tipo C","Vegito_SSj"), ("legendary","LSSJ","Vegito_SSj2"),
		("primal_c_type","Primal C","Vegito_SSj"), ("primal_legendary","Primal 1","Vegito_SSj"),
		("primal_legendary2","Primal 2","Vegito_SSj2"), ("primal_legendary3","Primal 3","Goku_SSj3"),
		("ssg","God","Vegito"), ("blue","Blue","Vegito_SSj"), ("blue_evolution","Blue Evolution","Vegito_SSj2"),
		("rose_ssg","Rosé God","Vegito"), ("rose","Rosé","Vegito_SSj"), ("rose2","Rosé 2","Vegito_SSj2"),
		("beast","Beast","Vegito_SSj2"), ("ui_sign","Instinto","Vegito"), ("ui_perfected","Instinto perfeito","Vegito"),
		("destroyer","Destruidor","Vegito"), ("ultra_ego","Ultra Ego","Vegito"),
		("ssj4","SSJ4","Ssj4Fusao"), ("ssj4_full_power","SSJ4 FP","Ssj4Fusao"), ("ssj4_limit_breaker","SSJ4 LB","Ssj4Fusao"),
		("primal_legendary4","Primal 4","Ssj4Fusao"), ("primal_legendary4_full_power","Primal 4 FP","Ssj4Fusao"),
		("primal_legendary4_limit_breaker","Primal 4 LB","Ssj4Fusao")
	];

	private CharacterVisual CriarFusao480(SubViewport tela, int linha, int x, int y, int zoom, string id)
	{
		var v = Preparar480(tela, Fusoes[linha%2] with { Jovem=linha<2 }, x, y, zoom);
		v.MarcarFormaDominada(id=="dominado");
		if(id.Length>0) MudarForma480(v,id=="dominado"?"ssj1":id);
		return v;
	}

	private async Task RevisarFusoes480((Facing Dir, string Estado, int Fase)[] poses)
	{
		string[] linhas = ["Dança jovem","Potara jovem","Dança adulta","Potara adulta"];
		var laboratorio=Tela();
		try
		{
			for(int k=0;k<4;k++)
			{
				var mesmo=CriarFusao480(laboratorio,k,160,256,4,"");
				foreach(string id in new[]{"ssj2","legendary","beast","ssj2","ssj4","blue","future_ssj",""})
				{
					MudarForma480(mesmo,id);
					Pose(mesmo,Facing.East,"default",0);
					var camadas=mesmo.CamadasDeTeste();
					var h=camadas.Single(c=>c.Nome=="cabelo").Sprite;
					var tex=(AtlasTexture)h.SpriteFrames.GetFrameTexture(h.Animation,h.Frame);
					string tipo=id switch {
						"ssj2"=>"|Ouro", "legendary" or "blue" or "beast"=>"|Luz", _=>""
					};
					var nome=EstilosFusao480.First(e=>e.Id==id).Cabelo;
					string arq=(k<2 && id!="ssj4"?"/Jovem/":"/Adulto/")+nome+".png"+tipo;
					Provar(tex.Atlas.ResourcePath.EndsWith(arq),$"Paleta na troca {k} {id} {tex.Atlas.ResourcePath}");
					if(id=="legendary")
					{
						var pele=camadas.Single(c=>c.Nome=="corpodaforma").Sprite;
						var auras=camadas.Where(c=>c.Nome.StartsWith("colada")).Select(c=>c.Sprite).ToArray();
						Provar(auras.Length==2 && auras.All(s=>s.Visible && s.GetIndex()<pele.GetIndex()),"Brilho externo "+k);
						mesmo.MarcarFusao(null);
						Provar(auras.All(s=>s.GetIndex()>h.GetIndex()),"Ordem sem a fusão "+k);
						mesmo.MarcarFusao(Fusoes[k%2].FusaoDe);
						Provar(auras.All(s=>s.GetIndex()<pele.GetIndex()),"Recupera brilho externo "+k);
					}
				}
				foreach(string id in new[]{"ssj1","ssj2","legendary","rose","blue_evolution","beast"})
				{
					var v=CriarFusao480(laboratorio,k,200,300,4,id);
					for(int j=0;j<193;j++)
					{
						var (d,estado,fase)=poses[j];
						Pose(v,d,estado,fase);
						var h=v.CamadasDeTeste().Single(c=>c.Nome=="cabelo").Sprite;
						int celula = CelulaDoSaiyajin(j,v.Jovem480);
						Provar(h.Visible && h.SpriteFrames.GetFrameTexture(h.Animation,h.Frame) is AtlasTexture a &&
							a.Region==new Rect2(celula%16*32,celula/16*40,32,40),$"Ciclo da fusão {k} {id} {j}");
					}
				}
			}
		}
		finally { laboratorio.Free(); }
		foreach(bool brilho in new[]{true,false})
		{
			var tela=Tela(1042);
			try
			{
				Topo(tela,"Fusões   /   Lendário", brilho ? "Os dois perfis e os movimentos com a aura do LSSJ." :
					"A mesma sequência sem a aura, para conferir a franja, as orelhas e a nuca.",brilho?"GENERATIONS    /    52":"GENERATIONS    /    53");
				int[] quadro=[2,3,46,122,156];
				string[] nomes=["Direita","Esquerda","Treino","Chute","Salto"];
				for(int k=0;k<4;k++)
				{
					int y=140+k*222;
					Texto(tela,16,y+89,164,linhas[k],17,Ouro,true);
					for(int i=0;i<quadro.Length;i++)
					{
						int x=183+i*216;
						if(k==0) Texto(tela,x,96,212,nomes[i],18,Claro);
						Caixa(tela,x,y,212,218,(k+i)%2==0?"516f88":"455f79");
						var v=CriarFusao480(tela,k,x+106,y+119,6,"legendary");
						var (d,estado,fase)=poses[quadro[i]];
						Pose(v,d,estado,fase);
						if(!brilho) foreach(var (nome,s) in v.CamadasDeTeste())
							if(nome.StartsWith("colada",StringComparison.Ordinal)) s.Visible=false;
					}
				}
				await Salvar(tela,brilho?"52-lendario":"53-encaixe",true,1042);
			}
			finally { tela.Free(); }
		}
		for(int pag=0; pag<4; ++pag)
		{
			int altura=pag==3?1234:1390;
			var tela=Tela(altura);
			try
			{
				Topo(tela,"Fusões   /   Transformações","Perfil, treino e chute. O SSJ4 assume a idade adulta durante a transformação.",$"GENERATIONS    /    {54+pag}");
				for(int k=0;k<4;k++)
				{
					int x=208+k*264;
					Texto(tela,x,92,260,linhas[k],17,Claro);
					for(int i=0;i<8 && pag*8+i<EstilosFusao480.Length;i++)
					{
						int y=130+i*156;
						var (id,nome,corte)=EstilosFusao480[pag*8+i];
						if(k==0) Texto(tela,18,y+56,186,nome,17,Ouro,true);
						Caixa(tela,x,y,260,152,(k+i)%2==0?"516f88":"455f79");
						for(int q=0;q<3;q++)
						{
							var v=CriarFusao480(tela,k,x+42+q*85,y+84,3,id);
							int j=q==0?3:q==1?46:122;
							var (dir,estado,fase)=poses[j];
							Pose(v,dir,estado,fase);
							var h=v.CamadasDeTeste().Single(t=>t.Nome=="cabelo").Sprite;
							string arquivo=h.GetMeta("src","").AsString();
							string cod=$"{id} {k} pose {j}";
							bool jovem=k<2 && corte!="Ssj4Fusao";
							Provar(h.Visible && v.Jovem480==jovem && arquivo.EndsWith((jovem?"/Jovem/":"/Adulto/")+corte+".png"),
								$"Cabelo da fusão {cod} {arquivo}");
							Provar(h.SpriteFrames.GetFrameTexture(h.Animation,h.Frame) is AtlasTexture a &&
								a.Region==new Rect2(j%16*32,j/16*40,32,40),"Célula da fusão "+cod);
						}
					}
				}
				await Salvar(tela,$"{54+pag}-formas",true,altura);
			}
			finally { tela.Free(); }
		}
	}
}
#endif