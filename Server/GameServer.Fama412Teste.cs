using Jandirus.Core.World;
using System.Text.Json;

namespace Jandirus.Server;

public sealed partial class GameServer
{
	// (2026-12-16, o pedido 412) So o cofre separado atravessa o wipe. Um nome reciclado, uma vaga trocada e um codigo velho nao bastam.
	private void TesteFama412(Action<bool, string> ok)
	{
		var f = new Fama412 { Poder = 97000, Faccao = "equipe", Grau = 8, Vingancas = 3, Arqui = "rival" };
		ok(!AlternarPeca412(f, 512) && f.EmUso == 0, "FAM412 vestir exige descoberta");
		string[] categorias = ["contratos", "raid", "campanha", "arqui", "dojo", "campeao", "invasao", "organizacao", "eco", "cidade", "expedicao", "desastre"];
		foreach (string categoria in categorias) Desbloquear412(f, PecaDaVitoria412(categoria));
		ok(f.Colecao == 1023 && Desbloquear412(f, PecaDaVitoria412("raid")) == 0 && PecaDaVitoria412("inventada") == 0, "FAM412 dez pecas sem premio repetido");
		ok(AlternarPeca412(f, 2) && f.EmUso == 2 && AlternarPeca412(f, 2) && f.EmUso == 0 && !AlternarPeca412(f, 3), "FAM412 nao aceita mascara composta");
		ok(Descobrir412(f, false, "Human") && !Descobrir412(f, false, "Human") && Descobrir412(f, true, "Lobo")
			&& f.Criaturas.Contains("Lobo") && !f.Especies.Contains("Lobo"), "FAM412 albuns distintos por especie");
		ok(PertoDaColecao412(Vec2.Zero, new Vec2(14 * ZoneCollision.TileSize, 0), null)
			&& !PertoDaColecao412(Vec2.Zero, new Vec2(14 * ZoneCollision.TileSize + 1, 0), null), "FAM412 fora da vista nao cataloga");
		var pessoa = new ServerPlayer { Conta = "quadro", Slot = 1 };
		var outra = new ServerPlayer { Conta = "quadro", Slot = 2 };
		var cofre = new Dictionary<string, Lembranca412>();
		string a = new('A', 24), b = new('B', 24);
		var album = new Tela412();
		var recibo = new Tela412();
		var falha = new Tela412();
		PainelDaColecao412(f, album, null);
		PainelDaColecao412(f, recibo, a);
		PainelDaColecao412(f, falha, "");
		ok(album.Quadro.Linhas.Count > 12 && recibo.Quadro.Linhas.Count == 3 && recibo.Quadro.Linhas[0].Rotulo.Contains(a)
			&& recibo.Acoes[^1] == "album" && falha.Quadro.Linhas.Count == 2 && falha.Acoes[^1] == "album", "FAM412 codigo cabe em uma pagina");
		ok(MontarReserva412(cofre, pessoa, f, 512, 10, a) && MontarReserva412(cofre, pessoa, f, 8, 10, b)
			&& cofre.Count == 1 && !cofre.ContainsKey(ResumoFama412(a)), "FAM412 nova escolha substitui o recibo");
		byte[] dados = JsonSerializer.SerializeToUtf8Bytes(cofre, Opcoes412);
		string conteudo = System.Text.Encoding.UTF8.GetString(dados);
		ok(!conteudo.Contains(b) && !conteudo.Contains("quadro") && !conteudo.Contains("Poder") && !conteudo.Contains("Faccao")
			&& !conteudo.Contains("Vingancas") && !conteudo.Contains("Arqui") && !conteudo.Contains("Zeni"), "FAM412 cofre sem ficha nem codigo aberto");
		var volta = JsonSerializer.Deserialize<Dictionary<string, Lembranca412>>(dados, Opcoes412)!;
		ok(LerReserva412(volta, pessoa, 10, b) == 0, "FAM412 so resgata em outro mundo");
		ok(LerReserva412(volta, outra, 11, b) == 0 && LerReserva412(volta, pessoa, 11, a) == 0, "FAM412 resgate exige vaga e recibo certos");
		volta[ResumoFama412(b)].ReservadoEm = 11;
		volta[ResumoFama412(b)].Personagem = pessoa.CriadoEm;
		ok(LerReserva412(volta, pessoa, 12, b) == 0 && LerReserva412(volta, new() { Conta = "quadro", Slot = 1, CriadoEm = 9 }, 11, b) == 0,
			"FAM412 recibo interrompido nao atravessa outro wipe nem troca de dono");
		var nova = new Fama412();
		Desbloquear412(nova, LerReserva412(volta, pessoa, 11, b));
		ok(nova.Colecao == 8 && nova.EmUso == 0 && nova.Poder == 0 && nova.Grau == 0 && nova.Especies.Count == 0, "FAM412 so uma peca atravessa o wipe");
	}
}
