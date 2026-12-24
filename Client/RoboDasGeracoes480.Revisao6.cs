#if DEBUG
using Godot;
using Jandirus.Core.World;
using System.Threading.Tasks;

namespace Jandirus.Client;

public partial class RoboDasGeracoes480
{
	private async Task Rev6Perfis480((Facing Dir,string Estado,int Fase)[] poses)
	{
		var troca = Tela(1136);
		try
		{
			Topo(troca, "Transformações   /   Troca de corpo", "O mesmo personagem passa pelas seis etapas. Os braços aparecem sem mangas para conferir o contorno.",
				"GENERATIONS    /    50");
			string[] rotulos = ["SSJ1", "Grade 2", "Grade 3", "Lendário", "Grade 2 de volta", "Base"];
			string[] etapas = ["ssj1","grade2","grade3","legendary","grade2",""];
			for (int i = 0; i < etapas.Length; i++)
			{
				int x = 18 + i * 208;
				Texto(troca,x,95,204,rotulos[i],17,Ouro);
				for (int k = 0; k < 4; k++)
				{
					int y = 135 + k * 247;
					bool jovem = k<2;
					Caixa(troca,x,y,204,243,(i+k)%2==0?"516f88":"455f79");
					var v = Vestir(troca,new Modelo("Vegeta","Vegeta",Regata,"Saiyan",Jovem:jovem,Cauda:true),x+96,y+130,6);
					for (int n=0;n<=i;n++)
					{
						bool bulk = n is 2 or 3;
						MudarForma480(v,etapas[n]);
						Pose(v,k%2==0?Facing.South:Facing.East,"default",0);
						var pilha = v.CamadasDeTeste();
						var corpo = pilha.Single(t=> t.Nome=="corpo").Sprite;
						var novo = pilha.FirstOrDefault(t=> t.Nome=="corpodaforma").Sprite;
						Provar(corpo.Visible==!bulk && (bulk ? novo is { Visible:true } : novo == null),
							$"Visibilidade {k} etapa {n}, chegada {i}");
						Provar(pilha.Single(t=>t.Nome=="olho").Sprite.SpriteFrames.GetMeta("g480","").AsString()==(jovem?"J41":"A41")+"-iris",
							"Íris do modelo durante a troca " + n);
					}
				}
			}
			await Salvar(troca,"50-troca",true,1136);
		}
		finally { troca.Free(); }
		var cabecas = Tela(1268);
		try
		{
			Topo(cabecas, "Encaixe do cabelo   /   Frente e perfis",
				"Dança, Potara e SSJ4 em repouso e defesa. Abaixo, a testa e a sobrancelha durante a transformação.", "GENERATIONS    /    51");
			string[] linha = ["Dança", "Potara", "Vegeta SSJ4", "SSJ1 jovem", "SSJ2 jovem", "Grade 3 adulto"];
			foreach (int i in Enumerable.Range(0,6))
			{
				int x=200+i*176;
				var dir = (i%3) switch {0=>Facing.South,1=>Facing.West,_=>Facing.East};
				Texto(cabecas,x,95,172,(i<3?"Em pé":"Defesa") + (i%3==0?"   ↓":i%3==1?"   ←":"   →"),17,Claro);
				for (int k=0;k<6;k++)
				{
					int y=135+187*k;
					if (i==0) Texto(cabecas,20,y+72,176,linha[k],16,Ouro,true);
					Caixa(cabecas,x,y,172,183,((i+k)%2)==0?"516f88":"455f79");
					var v = k<3 ? Preparar480(cabecas,k==2?Pelagens[2]:Fusoes[k],x+86,y+105,5)
						: Vestir(cabecas,new Modelo("SSJ","Vegeta",Regata,"Saiyan",Jovem:k!=5,Cauda:true),x+86,y+105,5);
					if(k>=3) MudarForma480(v,k==3?"ssj1":k==4?"ssj2":"grade3");
					Pose(v,dir,i<3?"default":"block",0);
				}
			}
			await Salvar(cabecas,"51-perfis",true,1268);
		}
		finally { cabecas.Free(); }
		// Entrada e saída das três formas, com as mesmas 193 poses da folha em cada idade.
		var ensaio = Tela();
		try
		{
			foreach (bool jovem in new[]{false,true})
			{
				foreach (string id in new[]{"grade3","grade2","legendary",""})
				{
					// O combo alterna quatro golpes. Cada ciclo de poses precisa começar pelo soco direito.
					var v = Vestir(ensaio,new Modelo("Bulk","Vegeta",Regata,"Saiyan",Jovem:jovem,Cauda:true),240,252,3);
					if (id=="grade2") MudarForma480(v,"grade3");
					if (id=="") MudarForma480(v,"legendary");
					MudarForma480(v,id);
					bool bulk = id is "grade3" or "legendary";
					for (int j=0;j<193;j++)
					{
						var (dir,estado,fase) = poses[j];
						Pose(v,dir,estado,fase);
						var p = v.CamadasDeTeste();
						var formas = p.Where(t=>(t.Nome is "corpo" or "corpodaforma") && t.Sprite.Visible).ToArray();
						Provar(formas.Length==1 && formas[0].Nome == (bulk ? "corpodaforma" : "corpo"),
							$"Corpo único {id}, jovem={jovem}, quadro {j}");
						if(formas.Length!=1) continue;
						var s = formas[0].Sprite;
						var tex=(AtlasTexture)s.SpriteFrames.GetFrameTexture(s.Animation,s.Frame);
						Provar((int)tex.Region.Position.Y/32*16+(int)tex.Region.Position.X/32 == CelulaDoSaiyajin(j,jovem),
							$"Quadro {j} do corpo visível em {id}");
						var cauda=p.Single(t=>t.Nome=="rabo").Sprite;
						Provar(Geracoes480.EncaixeDaCauda(s,cauda,jovem,out var pos) && pos==cauda.Offset &&
							cauda.FlipH==Geracoes480.EspelharCauda(jovem,CelulaDoSaiyajin(j,jovem)),$"Cauda do corpo visível em {id} {j}");
					}
				}
			}
		}
		finally { ensaio.Free(); }
	}
}
#endif
