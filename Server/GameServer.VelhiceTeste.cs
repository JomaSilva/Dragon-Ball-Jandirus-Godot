using System.Reflection;
using Godot;
using Jandirus.Core.Combat;
using Jandirus.Core.Races;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--velhiceteste` -- O QUE A IDADE FAZ (2026-12-02, o pedido 281). O dono: *"quando personagem chega sai do apice de idade
/// dele ... o cabelo dele fica branco e a cada 1 ano acima do lifespan da raca a chance dele morrer de velhice aumenta"*, *"ao sair da
/// idade apice, os ganhos de bp caem, porem ele ganha um desconto em todos os custos de ki"*, *"morrer pela idade desativa a opcao de
/// reviver do emna"* e *"enquanto morto ele perde os debuffs de idade"*. (2026-12-03, o pedido 282) A queda de poder pela idade foi refeita:
/// do auge ao lifespan uma reta de 1 a 0,90 (Humano 0,4% por ano), dali o peso do lifespan; a curva antiga do velho saiu (A8, A9, A13-A16).
///
/// O relogio da idade anda pela manivela de bancada da producao (`AdiantoDaIdadeDeTeste`) e o tempo so passa quando a bancada roda o tique
/// de producao (`TickFichas`). O dado do sorteio fica SEMPRE forcado (`DadoDaVelhiceDeTeste`, com um contador de consultas): ninguem morre
/// por acaso, e "nao sorteou" se prova por "o dado nao foi consultado". Os jogadores entram pela porta (clientes crus); o pacote de
/// aparencia que o vizinho recebe e lido do fio, pelo leitor do cliente.
///
///   A. AS TABELAS DO CORE, contra numeros escritos a mao: o auge, o lifespan, a chance, o peso no poder, o ganho, o Ki, a curva, a fase.
///   B. OS FUNIS DA FICHA, com fichas iguais menos a idade (e o morto ao lado): o `AgeDiv`, o `CapCheck`, o painel de ganho, o Ki.
///   C. O CABELO NO PACOTE: o bit 16 do segundo byte de marcas do `PeerLook`.
///   D. O GANCHO: cruzar o auge (subindo e descendo) reapresenta o corpo ao vizinho; o ano que nao cruza, nao.
///   E. OS AVISOS: cada frase da velhice, uma vez, so quando a idade sobe.
///   F. O SORTEIO: a primeira vista, a soma, o teto do passo, a hora, o desconto, o dado estrito, o bolso, o NPC.
///   G. A MORTE E O ENMA: a marca antes da morte, as frases, a mesa do Enma; o morto sem os debuffs; a volta a vida.
///   H. O FIO: o `IdadeMult` da ficha lenta, e o pedaco dele na assinatura.
///   I. O LOGIN: o relogio da velhice no disco, a hora fora do jogo que nao sorteia, e os avisos depois da data.
/// </summary>
public sealed partial class GameServer
{
	private bool _velhiceRodando, _velhiceJaRodou;
	private int _veOk, _veFalhou;

	/// <summary>Quantas vezes o dado da velhice foi consultado, e o numero que ele devolve (o dado da bancada).</summary>
	private int _chamadasDoDadoVe;
	private double _valorDoDadoVe = 0.999;

	private static readonly string[] ContasDaBancadaDaVelhice = ["bancada_velhice_anciao", "bancada_velhice_vizinho"];

	/// <summary>O NPC velho da familia F, enquanto esta no mundo (o `finally` o tira se a familia estourar no meio).</summary>
	private ServerPlayer? _npcDaVelhice;

	/// <summary>Os ids das mesas do Enma que a bancada poe no chao (e tira no fim).</summary>
	private const int IdDoPalcoDaVelhice = 2_810_000;

	private void AfirmarVe(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _veOk++; GD.Print($"[velhice]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _veFalhou++; GD.PrintErr($"[velhice]   FALHA {nome}   [{detalhe}]"); }
	}

	private void ApagarContasDaVelhice()
	{
		if (_store == null) return;
		foreach (string conta in ContasDaBancadaDaVelhice)
			try
			{
				string caminho = System.IO.Path.Combine(_store.Pasta, conta + ".json");
				if (System.IO.File.Exists(caminho)) System.IO.File.Delete(caminho);
			}
			catch (Exception e) { GD.PushWarning($"[velhice] nao apaguei '{conta}': {e.Message}"); }
	}

	private static bool PertoVe(double a, double b, double tol = 1e-6) => Math.Abs(a - b) <= tol;

	/// <summary>
	/// A MANIVELA: o relogio da idade anda <paramref name="ms"/> e o tique de producao roda uma vez. So envelhece quem esta em
	/// <paramref name="envelhecem"/> (o carimbo dele vira "agora", e o salto inteiro conta); o carimbo dos outros jogadores vai pra depois do
	/// salto, e nenhum mes corre pra eles.
	/// </summary>
	private void AndarDaVelhice(long ms, params ServerPlayer[] envelhecem)
	{
		long agora = RelogioDaIdadeMs();
		foreach (ServerPlayer p in Jogadores.ToList())
			p.IdadeContadaAteMs = Array.IndexOf(envelhecem, p) >= 0 ? agora : agora + ms;
		AdiantoDaIdadeDeTeste += ms;
		TickFichas();
	}

	/// <summary>A idade escrita a mao no corpo e na ficha (palco: sem o gancho de quem escreve a idade).</summary>
	private static void IdadeNaMaoDaVelhice(ServerPlayer p, int idade, int meses = 0)
	{
		p.Idade = idade;
		p.Ficha.Idade = idade;
		p.MesesDaIdade = meses;
		p.Ficha.Statify();
	}

	private static string IdadeEscritaDaVelhice(ServerPlayer? p) =>
		p == null ? "(sem corpo)" : $"{p.Idade}a{p.MesesDaIdade}m, morto={p.Ficha.dead}, velhice {p.MsDeVelhice} ms, vista {p.VelhiceVistaEmMs}";

	/// <summary>
	/// O SEGUNDO BYTE DE MARCAS do pacote de aparencia, lido como o cliente o le (`GameClient`, no `case S2C.PeerLook`) -- o molde e o
	/// `MarcaDoBebe` da `--filhosteste`. `Sobra` sao os bytes que ficaram sem leitor.
	/// </summary>
	private (int Marcas2, int Sobra) MarcasDaVelhice(ServerPlayer p)
	{
		var fio = new NetDataReader(PacoteDeAparencia(p).CopyData());
		fio.GetByte();
		fio.GetInt(); fio.GetString(Protocol.MaxNomeNoFio); fio.GetString(24); fio.GetString(8);
		fio.GetAppearance();
		fio.GetByte(); fio.GetByte(); fio.GetString(120);
		return (fio.GetByte(), fio.AvailableBytes);
	}

	private static bool CabeloBrancoVe(int marcas2) => (marcas2 & 16) != 0;

	/// <summary>
	/// O QUE O SERVIDOR ENTREGOU A CADA UM durante o gesto (`EscutaDeEntregas`: quem recebeu e o texto), devolvendo a escuta de antes.
	/// </summary>
	private static List<(int Para, string Autor, string Texto)> EntregasDaVelhice(Action gesto)
	{
		List<(int Para, string Autor, string Texto)>? antes = EscutaDeEntregas;
		List<(int Para, string Autor, string Texto)> todas = [];
		EscutaDeEntregas = todas;
		try { gesto(); }
		finally
		{
			EscutaDeEntregas = antes;
			antes?.AddRange(todas);
		}
		return todas;
	}

	private static List<string> ParaVe(List<(int Para, string Autor, string Texto)> entregas, ServerPlayer? quem) =>
		quem == null ? [] : [.. entregas.Where(e => e.Para == quem.Id).Select(e => e.Texto)];

	private static int ContaVe(List<string> falas, string texto) => falas.Count(f => f == texto);

	/// <summary>Move o corpo de zona sem passar por porta nenhuma (palco), nas duas listas que as funcoes de producao varrem.</summary>
	private void MoverDaVelhice(ServerPlayer p, ZoneKey zona, Vec2 pos)
	{
		ZoneList(p.Zone.Hash).Remove(p);
		p.Zone = zona;
		p.Pos = pos;
		ZoneList(zona.Hash).Add(p);
	}

	/// <summary>A mesa do Enma no chao, aos pes de quem vai falar com ele (palco: o verb so confere o alcance e a zona).</summary>
	private void EnmaNoChaoDaVelhice(ServerPlayer aosPesDe, int n)
	{
		var o = new Obra
		{
			Id = IdDoPalcoDaVelhice + n, Tipo = Alem.TipoDoEnma, Aparafusada = true,
			X = aosPesDe.Pos.X, Y = aosPesDe.Pos.Y, DonoConta = "", DonoNome = "",
		};
		o.PorZona(aosPesDe.Zone);
		_noChao.Add(o);
	}

	/// <summary>Uma ficha solta pra conta de poder: BP de um milhao, o tanque cheio, a idade e o estado dados.</summary>
	private static Fighter FichaDaVelhice(string raca, double idade, bool morto = false)
	{
		var f = new Fighter
		{
			Name = "ficha da velhice", Race = raca, BP = 1_000_000, Idade = idade,
			physoff = 5, physdef = 5, technique = 5, kioff = 5, kidef = 5, kiskill = 5, speed = 5, magiskill = 5,
			maxstamina = 100, stamina = 100,
		};
		f.dead = morto;
		f.Statify();
		f.Ki = f.MaxKi;
		f.PowerLevel();
		return f;
	}

	// =====================================================================
	// A ESCUTA DO PACOTE DE APARENCIA NO CLIENTE CRU
	// =====================================================================
	/// <summary>Os `S2C.PeerLook` que um cliente cru recebeu: de quem era o corpo e o segundo byte de marcas.</summary>
	private sealed class OuvidoDeLooksDaVelhice
	{
		public readonly List<(int Quem, int Marcas2)> Looks = [];
		public string? Erro;
	}

	/// <summary>
	/// PENDURA UM SEGUNDO OUVIDO no cliente cru: o leitor dele nao guarda o `PeerLook`, e a regua do gancho precisa do pacote que o VIZINHO
	/// recebeu. Pelo ouvinte de rede do proprio cliente (o campo privado `_ouvinte`, achado por reflexao), lendo os bytes do pacote desde
	/// o comeco -- o leitor do cliente ja andou o primeiro byte quando este ouvido roda. Sem o campo, a escuta nao se monta e o motivo fica em
	/// `Erro` (a regua que dependia dela e FALHA, nao pulada).
	/// </summary>
	private static OuvidoDeLooksDaVelhice OuvirLooksDaVelhice(ClienteCruDeTeste cli)
	{
		var ouvido = new OuvidoDeLooksDaVelhice();
		FieldInfo? campo = typeof(ClienteCruDeTeste).GetField("_ouvinte", BindingFlags.NonPublic | BindingFlags.Instance);
		if (campo?.GetValue(cli) is not EventBasedNetListener ouvinte)
		{
			ouvido.Erro = "o cliente cru nao tem mais o campo `_ouvinte` (EventBasedNetListener): a escuta do PeerLook nao se montou";
			return ouvido;
		}
		ouvinte.NetworkReceiveEvent += (_, r, _, _) =>
		{
			try
			{
				byte[] bytes = new byte[r.UserDataSize];
				Buffer.BlockCopy(r.RawData, r.UserDataOffset, bytes, 0, r.UserDataSize);
				var fio = new NetDataReader(bytes);
				if (fio.GetByte() != (byte)Protocol.S2C.PeerLook) return;
				int quem = fio.GetInt();
				fio.GetString(Protocol.MaxNomeNoFio); fio.GetString(24); fio.GetString(8);
				fio.GetAppearance();
				fio.GetByte(); fio.GetByte(); fio.GetString(120);
				ouvido.Looks.Add((quem, fio.GetByte()));
			}
			catch (Exception e) { ouvido.Erro = $"o PeerLook nao se leu: {e.Message}"; }
		};
		return ouvido;
	}

	// =====================================================================
	// A BANCADA
	// =====================================================================
	public void RodarBancadaDaVelhice(int porta)
	{
		if (_velhiceRodando || _velhiceJaRodou) return;
		_velhiceRodando = _velhiceJaRodou = true;
		_veOk = _veFalhou = 0;
		GD.Print("[velhice] ================ A VELHICE (o pedido 281, 2026-12-02) ================");

		ApagarContasDaVelhice();
		var c = new ClienteCruDeTeste[ContasDaBancadaDaVelhice.Length];
		for (int i = 0; i < c.Length; i++) c[i] = new ClienteCruDeTeste();
		var mesa = new MesaDeClientesCrus(this, porta, c);
		string contaA = ContasDaBancadaDaVelhice[0], contaB = ContasDaBancadaDaVelhice[1];

		long adiantoDeAntes = AdiantoDaIdadeDeTeste;
		Func<double>? dadoDeAntes = DadoDaVelhiceDeTeste;
		_chamadasDoDadoVe = 0;
		_valorDoDadoVe = 0.999;
		DadoDaVelhiceDeTeste = () => { _chamadasDoDadoVe++; return _valorDoDadoVe; };

		_npcDaVelhice = null;
		try
		{
			TabelasDaVelhice();
			FunisDaVelhice();

			GD.Print("[velhice] -- os jogadores entram pela porta --");
			ServerPlayer? a = mesa.EntraNoMundo(c[0], contaA, "Anciao");
			ServerPlayer? b = mesa.EntraNoMundo(c[1], contaB, "Vizinho");
			if (a != null && b != null && !b.Zone.Equals(a.Zone)) MoveToZone(b.Id, a.Zone, a.Pos + new Vec2(ZoneCollision.TileSize * 2, 0));
			AfirmarVe("(P0) PRECONDICAO: o anciao e o vizinho entraram pela porta, Humanos vivos de 18 anos, na mesma zona",
				a is { Race: "Human", Idade: 18 } && b is { Race: "Human", Idade: 18 } && !a.Ficha.dead && !b.Ficha.dead && a.Zone.Equals(b.Zone),
				$"anciao {a?.Race} {IdadeEscritaDaVelhice(a)} em {a?.Zone.Name}; vizinho {b?.Race} {IdadeEscritaDaVelhice(b)} em {b?.Zone.Name}");
			if (a == null || b == null) return;

			CabeloNoPacoteDaVelhice(a);
			OuvidoDeLooksDaVelhice ouvido = OuvirLooksDaVelhice(c[1]);
			GanchoEAvisosDaVelhice(mesa, ouvido, a, b);
			SorteioDaVelhice(a, b);
			MorteEEnmaDaVelhice(a, b);
			FioDaVelhice(mesa, c, a, b);
			LoginDaVelhice(mesa, c[0], contaA, a);
		}
		catch (Exception e)
		{
			AfirmarVe("(Z9) a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			if (_npcDaVelhice is { } npc && _players.ContainsKey(npc.Id)) RemoverNpc(npc);
			_npcDaVelhice = null;
			_noChao.RemoveAll(o => o.Id >= IdDoPalcoDaVelhice && o.Id < IdDoPalcoDaVelhice + 10);
			AdiantoDaIdadeDeTeste = adiantoDeAntes;
			DadoDaVelhiceDeTeste = dadoDeAntes;
			mesa.Fecha();
			ApagarContasDaVelhice();
			_velhiceRodando = false;
			GD.Print($"[velhice] ================ {_veOk} OK, {_veFalhou} FALHA(S) ================");
		}
	}

	// =====================================================================
	// A) AS TABELAS DO CORE
	// =====================================================================
	private void TabelasDaVelhice()
	{
		GD.Print("[velhice] -- A) as tabelas do Core, contra numeros escritos a mao --");
		AfirmarVe("(A1) o SORTEIO e de hora em hora (3.600.000 ms) e o maior passo que ele aceita por tique e um minuto (60.000 ms)",
			Envelhecimento.MsEntreSorteios == 3_600_000 && Envelhecimento.MaiorPassoDoSorteioMs == 60_000,
			$"{Envelhecimento.MsEntreSorteios} / {Envelhecimento.MaiorPassoDoSorteioMs}");

		AfirmarVe("(A2) SAIU DO APICE e o `>` estrito: Humano 50 nao, 51 sim; Saiyajin 80 nao, 81 sim; Saibaman 10 nao, 11 sim; Majin nunca",
			!Envelhecimento.PassouDoAuge("Human", 50) && Envelhecimento.PassouDoAuge("Human", 51)
			&& !Envelhecimento.PassouDoAuge("Saiyan", 80) && Envelhecimento.PassouDoAuge("Saiyan", 81)
			&& !Envelhecimento.PassouDoAuge("Saibaman", 10) && Envelhecimento.PassouDoAuge("Saibaman", 11)
			&& !Envelhecimento.PassouDoAuge("Majin", 1_000_000));

		AfirmarVe("(A3) NO MAXIMO O AUGE: Humano 80 -> 50, Humano 30 -> 30, Saibaman 25 -> 10; o Majin (imortal) fica com os 5000",
			Envelhecimento.NoMaximoOAuge("Human", 80) == 50 && Envelhecimento.NoMaximoOAuge("Human", 30) == 30
			&& Envelhecimento.NoMaximoOAuge("Saibaman", 25) == 10 && Envelhecimento.NoMaximoOAuge("Majin", 5000) == 5000,
			$"{Envelhecimento.NoMaximoOAuge("Human", 80)} {Envelhecimento.NoMaximoOAuge("Saibaman", 25)} {Envelhecimento.NoMaximoOAuge("Majin", 5000)}");

		AfirmarVe("(A4) O LIFESPAN e `>=` auge x 1,5 (Humano 74 nao, 75 sim; Saiyajin 119/120; Saibaman 14/15; Majin nunca), e os anos alem sao INTEIROS",
			!Envelhecimento.ChegouAoFimDaVida("Human", 74) && Envelhecimento.ChegouAoFimDaVida("Human", 75)
			&& !Envelhecimento.ChegouAoFimDaVida("Saiyan", 119) && Envelhecimento.ChegouAoFimDaVida("Saiyan", 120)
			&& !Envelhecimento.ChegouAoFimDaVida("Saibaman", 14) && Envelhecimento.ChegouAoFimDaVida("Saibaman", 15)
			&& !Envelhecimento.ChegouAoFimDaVida("Majin", 1e9)
			&& Envelhecimento.AnosAlemDaVida("Human", 74) == 0 && Envelhecimento.AnosAlemDaVida("Human", 75) == 0
			&& Envelhecimento.AnosAlemDaVida("Human", 75.9) == 0 && Envelhecimento.AnosAlemDaVida("Human", 76) == 1
			&& Envelhecimento.AnosAlemDaVida("Human", 92) == 17 && Envelhecimento.AnosAlemDaVida("Majin", 1e9) == 0,
			$"75.9 -> {Envelhecimento.AnosAlemDaVida("Human", 75.9)}, 92 -> {Envelhecimento.AnosAlemDaVida("Human", 92)}");

		double[] chance = [.. new double[] { 74, 75, 76, 80, 92, 93, 500 }.Select(i => Envelhecimento.ChanceDeMorrerDeVelhice("Human", i))];
		AfirmarVe("(A5) A CHANCE DE MORRER por sorteio (Humano): 74 -> 0; 75 -> 10%; 76 -> 15%; 80 -> 35%; 92 -> 95%; 93 e 500 -> 100%; Majin -> 0",
			PertoVe(chance[0], 0) && PertoVe(chance[1], 0.10) && PertoVe(chance[2], 0.15) && PertoVe(chance[3], 0.35)
			&& PertoVe(chance[4], 0.95) && PertoVe(chance[5], 1) && PertoVe(chance[6], 1)
			&& Envelhecimento.ChanceDeMorrerDeVelhice("Majin", 1e9) == 0,
			string.Join(" ", chance.Select(x => x.ToString("0.###"))));

		double[] peso = [.. new double[] { 74, 75, 76, 80, 90, 91, 95 }.Select(i => Envelhecimento.PoderNoFimDaVida("Human", i))];
		AfirmarVe("(A6) O PESO DO LIFESPAN no poder (Humano): 74 -> 1; 75 -> 0,90; 76 -> 0,85; 80 -> 0,65; 90 -> 0,15; 91 e 95 -> o piso 0,10; Majin -> 1",
			PertoVe(peso[0], 1) && PertoVe(peso[1], 0.90) && PertoVe(peso[2], 0.85) && PertoVe(peso[3], 0.65)
			&& PertoVe(peso[4], 0.15) && PertoVe(peso[5], 0.10) && PertoVe(peso[6], 0.10)
			&& Envelhecimento.PoderNoFimDaVida("Majin", 1e9) == 1,
			string.Join(" ", peso.Select(x => x.ToString("0.###"))));

		AfirmarVe("(A7) O GANHO E O KI DA IDADE: x0,75 depois do auge (Humano 51), x1 no auge (50) e no Majin de 5000",
			Envelhecimento.GanhoDaIdade("Human", 50) == 1 && PertoVe(Envelhecimento.GanhoDaIdade("Human", 51), 0.75)
			&& Envelhecimento.GanhoDaIdade("Majin", 5000) == 1
			&& Envelhecimento.KiDaIdade("Human", 50) == 1 && PertoVe(Envelhecimento.KiDaIdade("Human", 51), 0.75)
			&& Envelhecimento.KiDaIdade("Majin", 5000) == 1,
			$"ganho 51 -> {Envelhecimento.GanhoDaIdade("Human", 51)}, ki 51 -> {Envelhecimento.KiDaIdade("Human", 51)}");

		// (2026-12-03, o pedido 282) a curva so cresce: o ramo do velho (`auge / idade`, que dava 35/36 aos 75) saiu -- Humano de 60, 75 e
		// 100 vale 1 nela. A crianca: f(r) = -0,25 r^2 + 0,5 r + 0,75; Saibaman 5 (r = 5/10 = 0,5) -> -0,0625 + 0,25 + 0,75 = 0,9375;
		// Humano 18 (r = 0,72) -> -0,1296 + 0,36 + 0,75 = 0,9804
		double[] curva = [.. new double[] { 60, 75, 100 }.Select(i => Envelhecimento.DivisorDeIdade("Human", i))];
		AfirmarVe("(A8) A CURVA cresce ate min(25, auge) e PARA: Saibaman 5 -> 0,9375 e 10 -> 1; Humano 18 -> 0,9804; 60, 75 e 100 -> 1 (sem declinio)",
			PertoVe(Envelhecimento.DivisorDeIdade("Saibaman", 5), 0.9375) && PertoVe(Envelhecimento.DivisorDeIdade("Saibaman", 10), 1)
			&& PertoVe(Envelhecimento.DivisorDeIdade("Human", 18), 0.9804) && curva.All(x => PertoVe(x, 1)),
			$"{Envelhecimento.DivisorDeIdade("Saibaman", 5):0.######} {Envelhecimento.DivisorDeIdade("Saibaman", 10):0.######} "
			+ $"{Envelhecimento.DivisorDeIdade("Human", 18):0.######} | 60/75/100: {string.Join(" ", curva.Select(x => x.ToString("0.######")))}");

		// (2026-12-03, o pedido 282) Humano: 60 -> 1 - 0,004 x 10 = 0,96; 75 -> 0,90; 76 -> 1 - (0,10 + 0,05) = 0,85; 90 -> 1 - (0,10 + 15 x
		// 0,05) = 0,15; 91 -> 1 - (0,10 + 16 x 0,05) = 0,10; 95 -> 1 - (0,10 + 20 x 0,05) = -0,10, o piso 0,10
		double[] vivo = [.. new double[] { 18, 60, 75, 76, 90, 91, 95 }.Select(i => Envelhecimento.PoderDaIdade("Human", i, morto: false))];
		AfirmarVe("(A9) O PODER DA IDADE do vivo (Humano): 18 -> 0,9804; 60 -> 0,96; 75 -> 0,90; 76 -> 0,85; 90 -> 0,15; 91 -> 0,10; 95 -> o piso 0,10",
			PertoVe(vivo[0], 0.9804) && PertoVe(vivo[1], 0.96) && PertoVe(vivo[2], 0.90) && PertoVe(vivo[3], 0.85)
			&& PertoVe(vivo[4], 0.15) && PertoVe(vivo[5], 0.10) && PertoVe(vivo[6], 0.10),
			string.Join(" ", vivo.Select(x => x.ToString("0.######"))));
		// Saibaman (auge 10, lifespan 15, 2% por ano): 12 -> 1 - 0,02 x 2 = 0,96; 15 -> 0,90; 25 -> 1 - (0,10 + 10 x 0,05) = 0,40
		double[] saibaman = [.. new double[] { 5, 10, 12, 15, 25 }.Select(i => Envelhecimento.PoderDaIdade("Saibaman", i, morto: false))];
		AfirmarVe("(A10) ...e do Saibaman (auge 10, lifespan 15): 5 -> 0,9375; 10 -> 1; 12 -> 0,96; 15 -> 0,90; 25 -> 0,40",
			PertoVe(saibaman[0], 0.9375) && PertoVe(saibaman[1], 1) && PertoVe(saibaman[2], 0.96) && PertoVe(saibaman[3], 0.90)
			&& PertoVe(saibaman[4], 0.40),
			string.Join(" ", saibaman.Select(x => x.ToString("0.######"))));
		AfirmarVe("(A11) O MORTO CONTA NO MAXIMO O AUGE: Humano morto de 80 e de 90 -> 1; a crianca morta de 10 continua 0,91; o Majin -> 1 vivo e morto",
			PertoVe(Envelhecimento.PoderDaIdade("Human", 80, morto: true), 1) && PertoVe(Envelhecimento.PoderDaIdade("Human", 90, morto: true), 1)
			&& PertoVe(Envelhecimento.PoderDaIdade("Human", 10, morto: true), 0.91)
			&& Envelhecimento.PoderDaIdade("Majin", 5000, morto: false) == 1 && Envelhecimento.PoderDaIdade("Majin", 5000, morto: true) == 1,
			$"{Envelhecimento.PoderDaIdade("Human", 80, morto: true):0.######} {Envelhecimento.PoderDaIdade("Human", 10, morto: true):0.######}");

		string[] fases =
		[
			Envelhecimento.Fase("Human", 18), Envelhecimento.Fase("Human", 30), Envelhecimento.Fase("Human", 50), Envelhecimento.Fase("Human", 51),
			Envelhecimento.Fase("Human", 75), Envelhecimento.Fase("Majin", 5000), Envelhecimento.Fase("Saibaman", 5), Envelhecimento.Fase("Saibaman", 10),
			Envelhecimento.Fase("Saibaman", 11), Envelhecimento.Fase("Saibaman", 15),
		];
		AfirmarVe("(A12) AS FASES: Humano 18 crescendo, 30 e 50 no auge, 51 em declinio, 75 no fim da vida; Majin nao envelhece; Saibaman 5/10/11/15",
			fases.SequenceEqual(["ainda crescendo", "no auge", "no auge", "em declínio", "no fim da vida", "não envelhece",
								 "ainda crescendo", "no auge", "em declínio", "no fim da vida"]),
			string.Join(" | ", fases));

		// ---- (2026-12-03, o pedido 282) a queda lenta entre o auge e o lifespan ----
		// 10% repartidos pela distancia: Humano 0,10 / (75 - 50) = 0,004; Saiyajin 0,10 / (120 - 80) = 0,0025; Saibaman 0,10 / (15 - 10) = 0,02
		double[] queda = [.. new[] { "Human", "Saiyan", "Saibaman", "Majin" }.Select(Envelhecimento.QuedaPorAnoNoDeclinio)];
		AfirmarVe("(A13) A QUEDA POR ANO entre o auge e o lifespan: Humano 0,004; Saiyajin 0,0025; Saibaman 0,02; o Majin (imortal) 0",
			PertoVe(queda[0], 0.004, 1e-12) && PertoVe(queda[1], 0.0025, 1e-12) && PertoVe(queda[2], 0.02, 1e-12) && queda[3] == 0,
			string.Join(" ", queda.Select(x => x.ToString("0.########"))));

		// Humano: 51 -> 1 - 0,004 x 1 = 0,996; 60 -> 0,96; 74 -> 1 - 0,004 x 24 = 0,904; 76 -> o peso do lifespan 0,85 (a reta daria 0,896);
		// Saiyajin 100 -> 1 - 0,0025 x 20 = 0,95; Saibaman 12 -> 0,96
		double[] velhice = [.. new double[] { 30, 50, 51, 60, 74, 75, 76, 90 }.Select(i => Envelhecimento.PoderDaVelhice("Human", i))];
		AfirmarVe("(A14) A VELHICE NO PODER (Humano): 30 e 50 -> 1; 51 -> 0,996; 60 -> 0,96; 74 -> 0,904; 75 -> 0,90; 76 -> 0,85; 90 -> 0,15",
			PertoVe(velhice[0], 1) && PertoVe(velhice[1], 1) && PertoVe(velhice[2], 0.996) && PertoVe(velhice[3], 0.96)
			&& PertoVe(velhice[4], 0.904) && PertoVe(velhice[5], 0.90) && PertoVe(velhice[6], 0.85) && PertoVe(velhice[7], 0.15),
			string.Join(" ", velhice.Select(x => x.ToString("0.######"))));
		AfirmarVe("(A15) ...e nas outras racas: Saiyajin 100 -> 0,95; Saibaman 5 -> 1 e 12 -> 0,96; Majin de 5000 -> 1",
			PertoVe(Envelhecimento.PoderDaVelhice("Saiyan", 100), 0.95) && PertoVe(Envelhecimento.PoderDaVelhice("Saibaman", 5), 1)
			&& PertoVe(Envelhecimento.PoderDaVelhice("Saibaman", 12), 0.96) && PertoVe(Envelhecimento.PoderDaVelhice("Majin", 5000), 1),
			$"{Envelhecimento.PoderDaVelhice("Saiyan", 100):0.######} {Envelhecimento.PoderDaVelhice("Saibaman", 5):0.######} "
			+ $"{Envelhecimento.PoderDaVelhice("Saibaman", 12):0.######} {Envelhecimento.PoderDaVelhice("Majin", 5000):0.######}");

		// A EMENDA: o ultimo ano da reta (74 -> 0,904) e o primeiro do lifespan (75 -> 0,90) ficam a 0,004 um do outro -- um passo da reta, e
		// nao um degrau (a conta antiga ia de 0,9737 aos 74 a 0,875 aos 75)
		double p74 = Envelhecimento.PoderDaIdade("Human", 74, morto: false), p75 = Envelhecimento.PoderDaIdade("Human", 75, morto: false);
		AfirmarVe("(A16) SEM DEGRAU no lifespan: o PODER DA IDADE do Humano vivo vale 0,904 aos 74 e 0,90 aos 75 (a diferenca e o passo 0,004)",
			PertoVe(p74, 0.904) && PertoVe(p75, 0.90) && PertoVe(p74 - p75, 0.004), $"74 -> {p74:0.######}; 75 -> {p75:0.######}");
	}

	// =====================================================================
	// B) OS FUNIS DA FICHA
	// =====================================================================
	private void FunisDaVelhice()
	{
		GD.Print("[velhice] -- B) os funis da ficha: fichas iguais menos a idade, e o morto ao lado --");
		Fighter jovem = FichaDaVelhice("Human", 30), velho = FichaDaVelhice("Human", 76), mortoVelho = FichaDaVelhice("Human", 76, morto: true);
		Fighter ancia = FichaDaVelhice("Human", 95);
		// (2026-12-03, o pedido 282) o velho de 76: 1 - (0,10 + 0,05) = 0,85 (era 0,825130, a curva antiga de 50/76 vezes 0,85)
		AfirmarVe("(B1) O `AgeDiv` DEPOIS DO `PowerLevel`: o jovem de 30 -> 1; o velho de 76 -> 0,85; o MESMO velho morto -> 1; o de 95 -> o piso 0,10",
			PertoVe(jovem.AgeDiv, 1) && PertoVe(velho.AgeDiv, 0.85) && PertoVe(mortoVelho.AgeDiv, 1) && PertoVe(ancia.AgeDiv, 0.10),
			$"{jovem.AgeDiv:0.######} {velho.AgeDiv:0.######} {mortoVelho.AgeDiv:0.######} {ancia.AgeDiv:0.######}");
		double razao = jovem.expressedBP > 0 ? velho.expressedBP / jovem.expressedBP : 0;
		AfirmarVe("(B2) ...e o PODER EXPRESSO do velho e 0,85 do jovem (o mesmo BP, o mesmo tanque)",
			PertoVe(razao, 0.85, 1e-4), $"{velho.expressedBP:N0} / {jovem.expressedBP:N0} = {razao:0.######}");
		// (2026-12-03, o pedido 282) ENTRE O AUGE E O LIFESPAN a queda lenta ja vale na ficha: 1 - 0,004 x (60 - 50) = 0,96; o morto, 1
		Fighter vivo60 = FichaDaVelhice("Human", 60), morto60 = FichaDaVelhice("Human", 60, morto: true);
		double razao60 = jovem.expressedBP > 0 ? vivo60.expressedBP / jovem.expressedBP : 0;
		AfirmarVe("(B11) O `AgeDiv` do Humano VIVO de 60 e 0,96 (e o expresso, 0,96 do jovem); o MESMO de 60 morto -> 1",
			PertoVe(vivo60.AgeDiv, 0.96) && PertoVe(razao60, 0.96, 1e-4) && PertoVe(morto60.AgeDiv, 1),
			$"vivo {vivo60.AgeDiv:0.######} (expresso {razao60:0.######} do jovem), morto {morto60.AgeDiv:0.######}");

		double gJovem = jovem.CapCheck(100), gVelho = velho.CapCheck(100), gMorto = mortoVelho.CapCheck(100);
		AfirmarVe("(B3) O `CapCheck` rende x0,75 no velho vivo e x1 no velho morto (o mesmo ganho bruto de 100)",
			gJovem > 0 && PertoVe(gVelho / gJovem, 0.75, 1e-9) && PertoVe(gMorto / gJovem, 1, 1e-9),
			$"jovem {gJovem:0.####}, velho {gVelho:0.####}, morto {gMorto:0.####}");
		Fighter jovemB = FichaDaVelhice("Human", 30), velhoB = FichaDaVelhice("Human", 76);
		jovemB.BPBuffer = 40;
		velhoB.BPBuffer = 40;
		double bJovem = jovemB.CapCheck(100), bVelho = velhoB.CapCheck(100);
		AfirmarVe("(B4) ...e o corte vem DEPOIS do `BPBuffer`: com 40 no buffer o velho rende 0,75 de (100 + 40), e nao (75 + 40)/140 = 0,8214",
			bJovem > 0 && PertoVe(bVelho / bJovem, 0.75, 1e-9) && jovemB.BPBuffer == 0 && velhoB.BPBuffer == 0,
			$"jovem {bJovem:0.####}, velho {bVelho:0.####}, razao {(bJovem > 0 ? bVelho / bJovem : 0):0.######}");

		double mJovem = jovem.MultiplicadorDeGanho(), mVelho = velho.MultiplicadorDeGanho(), mMorto = mortoVelho.MultiplicadorDeGanho();
		AfirmarVe("(B5) O PAINEL DE GANHO (`MultiplicadorDeGanho`): o velho vivo le x0,75 do jovem; o velho morto, x1",
			mJovem > 0 && PertoVe(mVelho / mJovem, 0.75, 1e-9) && PertoVe(mMorto / mJovem, 1, 1e-9),
			$"jovem {mJovem:0.####}, velho {mVelho:0.####}, morto {mMorto:0.####}");

		Fighter jovemMorto = FichaDaVelhice("Human", 30, morto: true);
		AfirmarVe("(B6) O FATOR DE KI: jovem vivo 1; velho vivo 0,75; jovem morto 0,75; velho morto 0,5625 (o desconto da idade fica com o morto)",
			PertoVe(jovem.FatorDeKiDoEstado, 1) && PertoVe(velho.FatorDeKiDoEstado, 0.75) && PertoVe(jovemMorto.FatorDeKiDoEstado, 0.75)
			&& PertoVe(mortoVelho.FatorDeKiDoEstado, 0.5625),
			$"{jovem.FatorDeKiDoEstado} {velho.FatorDeKiDoEstado} {jovemMorto.FatorDeKiDoEstado} {mortoVelho.FatorDeKiDoEstado}");
		foreach (Fighter f in new[] { jovem, velho, mortoVelho }) f.MaxKi = 1000;
		double sJovem = Cansaco.KiDoSoco(jovem, 1), sVelho = Cansaco.KiDoSoco(velho, 1), sMorto = Cansaco.KiDoSoco(mortoVelho, 1);
		AfirmarVe("(B7) ...e um custo de verdade passa por ele: o Ki do soco (o mesmo tanque de 1000) sai 0,75 no velho e 0,5625 no velho morto",
			sJovem > 0 && PertoVe(sVelho / sJovem, 0.75, 1e-9) && PertoVe(sMorto / sJovem, 0.5625, 1e-9),
			$"jovem {sJovem:0.####}, velho {sVelho:0.####}, morto {sMorto:0.####}");

		AfirmarVe("(B8) `Fighter.GanhoDaIdade`: o velho vivo 0,75; o velho morto 1; o jovem 1",
			PertoVe(velho.GanhoDaIdade, 0.75) && mortoVelho.GanhoDaIdade == 1 && jovem.GanhoDaIdade == 1,
			$"{velho.GanhoDaIdade} {mortoVelho.GanhoDaIdade} {jovem.GanhoDaIdade}");
		Fighter vivo80 = FichaDaVelhice("Human", 80), morto80 = FichaDaVelhice("Human", 80, morto: true);
		// (2026-12-03, o pedido 282) a velhice INTEIRA sai: o vivo de 80 por 0,65 (1 - (0,10 + 5 x 0,05)) e o vivo de 60 por 0,96 -- este o
		// peso do lifespan sozinho deixaria com o expresso
		AfirmarVe("(B9) `ExpressoSemAVelhice`: o vivo de 80 divide o expresso por 0,65 e o de 60 por 0,96; o morto de 80 e o jovem ficam com o expresso",
			vivo80.expressedBP > 0 && PertoVe(vivo80.ExpressoSemAVelhice, vivo80.expressedBP / 0.65, vivo80.expressedBP * 1e-9)
			&& vivo60.expressedBP > 0 && PertoVe(vivo60.ExpressoSemAVelhice, vivo60.expressedBP / 0.96, vivo60.expressedBP * 1e-9)
			&& morto80.ExpressoSemAVelhice == morto80.expressedBP && jovem.ExpressoSemAVelhice == jovem.expressedBP,
			$"vivo80 {vivo80.ExpressoSemAVelhice:N0} de {vivo80.expressedBP:N0}; vivo60 {vivo60.ExpressoSemAVelhice:N0} de {vivo60.expressedBP:N0}; "
			+ $"morto {morto80.ExpressoSemAVelhice:N0} de {morto80.expressedBP:N0}");
		Fighter majinMorto = FichaDaVelhice("Majin", 5000, morto: true);
		AfirmarVe("(B10) `IdadeDaCopia`: o vivo de 80 -> 80; o morto de 80 -> 50 (o auge); o morto de 30 -> 30; o Majin morto de 5000 -> 5000",
			vivo80.IdadeDaCopia == 80 && morto80.IdadeDaCopia == 50 && jovemMorto.IdadeDaCopia == 30 && majinMorto.IdadeDaCopia == 5000,
			$"{vivo80.IdadeDaCopia} {morto80.IdadeDaCopia} {jovemMorto.IdadeDaCopia} {majinMorto.IdadeDaCopia}");
	}

	// =====================================================================
	// C) O CABELO NO PACOTE
	// =====================================================================
	private void CabeloNoPacoteDaVelhice(ServerPlayer a)
	{
		GD.Print("[velhice] -- C) o cabelo branco no pacote de aparencia (o bit 16 do segundo byte de marcas) --");
		try
		{
			IdadeNaMaoDaVelhice(a, 50);
			(int m50, int s50) = MarcasDaVelhice(a);
			IdadeNaMaoDaVelhice(a, 51);
			(int m51, int s51) = MarcasDaVelhice(a);
			AfirmarVe("(C1) O HUMANO DE 50 vai sem o bit 16 e o de 51 com ele -- e o pacote fecha sem sobrar byte",
				!CabeloBrancoVe(m50) && CabeloBrancoVe(m51) && s50 == 0 && s51 == 0, $"50: {m50} (sobra {s50}); 51: {m51} (sobra {s51})");

			a.Ficha.dead = true;
			(int mMorto, _) = MarcasDaVelhice(a);
			a.Ficha.dead = false;
			AfirmarVe("(C2) O MORTO DE 51 continua de cabelo branco", CabeloBrancoVe(mMorto), $"marcas2 {mMorto}");

			IdadeNaMaoDaVelhice(a, 5000);
			(int mHumano5000, _) = MarcasDaVelhice(a);
			a.Ficha.Race = "Majin";
			(int mMajin, _) = MarcasDaVelhice(a);
			a.Ficha.Race = "Human";
			AfirmarVe("(C3) O MAJIN (imortal) de 5000 anos vai sem o bit -- e a mesma ficha, Humana, vai com ele",
				!CabeloBrancoVe(mMajin) && CabeloBrancoVe(mHumano5000), $"Majin {mMajin}, Humano {mHumano5000}");

			IdadeNaMaoDaVelhice(a, 51);
			a.LookDeFusao = a.Visual.Copiar();
			(int mFundido, _) = MarcasDaVelhice(a);
			a.LookDeFusao = null;
			(int mProprio, _) = MarcasDaVelhice(a);
			AfirmarVe("(C4) O CORPO QUE NAO E O PROPRIO (vestindo a aparencia de uma fusao) vai sem o bit; o mesmo corpo de volta ao proprio, com ele",
				!CabeloBrancoVe(mFundido) && CabeloBrancoVe(mProprio), $"fundido {mFundido}, proprio {mProprio}");
		}
		finally
		{
			a.Ficha.dead = false;
			a.Ficha.Race = "Human";
			a.LookDeFusao = null;
			IdadeNaMaoDaVelhice(a, 18);
		}
	}

	// =====================================================================
	// D/E) O GANCHO E OS AVISOS
	// =====================================================================
	private void GanchoEAvisosDaVelhice(MesaDeClientesCrus mesa, OuvidoDeLooksDaVelhice ouvido, ServerPlayer a, ServerPlayer b)
	{
		GD.Print("[velhice] -- D/E) o gancho (o vizinho ve o cabelo) e os avisos da velhice, pelo relogio e pelo tique de producao --");
		const long MesComFolga = 37 * 60_000;   // 37 min: um mes de idade (36 min) com folga dos dois lados
		// (2026-12-03, o pedido 282) o aviso do auge diz a queda por ano da raca (Humano 0,10 / 25 = 0,4%); o do lifespan, 10% (1 - 0,90); o
		// do ano seguinte, 15% (1 - 0,85). O decimal pela MESMA interpolacao do servidor (a cultura do processo)
		string auge = "Você passou do auge da sua raça: o cabelo embranquece, o poder passa a cair "
					+ $"{0.4:0.####}% por ano até o fim da vida, os ganhos de BP caem 25% e todo custo de Ki fica 25% menor.";
		string fimDaVida = "Você chegou ao fim da vida da sua raça: a cada hora no jogo há 10% de chance de morrer de velhice, e o seu poder está "
						 + $"{10:0.#}% menor. Só a juventude das Esferas do Dragão desfaz.";
		string aperta = $"A velhice aperta: 15% de chance de morrer a cada hora, poder {15:0.#}% menor.";
		bool DaVelhice(string f) => f.StartsWith("Você passou do auge", StringComparison.Ordinal)
								 || f.StartsWith("Você chegou ao fim da vida", StringComparison.Ordinal)
								 || f.StartsWith("A velhice aperta", StringComparison.Ordinal);
		List<(int Quem, int Marcas2)> LooksDoAnciao() => [.. ouvido.Looks.Where(l => l.Quem == a.Id)];

		AfirmarVe("(D0) a escuta do PeerLook no vizinho se montou", ouvido.Erro == null, ouvido.Erro ?? "");

		// ---- cruzar o auge pelo relogio ----
		IdadeNaMaoDaVelhice(a, 50, 9);
		mesa.Bombeia(() => false, 200);
		ouvido.Looks.Clear();
		List<string> f51 = ParaVe(EntregasDaVelhice(() => AndarDaVelhice(MesComFolga, a)), a);
		bool chegou = mesa.Bombeia(() => LooksDoAnciao().Count > 0, 2000);
		AfirmarVe("(D1) CRUZAR O AUGE PELO RELOGIO (50a9m + 37 min -> 51) reapresenta o corpo: o vizinho recebe um PeerLook do anciao com o bit 16",
			a.Idade == 51 && chegou && LooksDoAnciao().Any(l => CabeloBrancoVe(l.Marcas2)),
			$"{IdadeEscritaDaVelhice(a)}; looks {string.Join(",", LooksDoAnciao().Select(l => l.Marcas2))} {ouvido.Erro}");
		AfirmarVe("(E1) ...e ele ouve 'Você faz 51 anos.' e o aviso do auge, UMA vez cada, e nada do fim da vida",
			ContaVe(f51, "Você faz 51 anos.") == 1 && ContaVe(f51, auge) == 1 && !f51.Any(f => f.StartsWith("Você chegou ao fim", StringComparison.Ordinal)),
			Ultimos(f51));

		// ---- o ano que nao cruza ----
		IdadeNaMaoDaVelhice(a, 51, 9);
		mesa.Bombeia(() => false, 200);
		ouvido.Looks.Clear();
		List<string> f52 = ParaVe(EntregasDaVelhice(() => AndarDaVelhice(MesComFolga, a)), a);
		mesa.Bombeia(() => false, 600);
		AfirmarVe("(D2) O ANO QUE NAO CRUZA O AUGE (51 -> 52) nao reapresenta: o vizinho nao recebe PeerLook do anciao",
			a.Idade == 52 && LooksDoAnciao().Count == 0 && ouvido.Erro == null,
			$"{IdadeEscritaDaVelhice(a)}; looks {LooksDoAnciao().Count} {ouvido.Erro}");
		AfirmarVe("(E2) ...e o aviso do auge NAO se repete (so 'Você faz 52 anos.')",
			ContaVe(f52, "Você faz 52 anos.") == 1 && !f52.Any(DaVelhice), Ultimos(f52));

		// ---- o lifespan e o ano seguinte ----
		IdadeNaMaoDaVelhice(a, 74, 9);
		List<string> f75 = ParaVe(EntregasDaVelhice(() => AndarDaVelhice(MesComFolga, a)), a);
		AfirmarVe("(E3) CHEGAR AO LIFESPAN (74a9m -> 75): o aviso do fim da vida, com 10% e 10%, UMA vez -- e nem o do auge nem o 'aperta'",
			a.Idade == 75 && ContaVe(f75, fimDaVida) == 1 && f75.Count(DaVelhice) == 1, $"{IdadeEscritaDaVelhice(a)} | {Ultimos(f75)}");
		IdadeNaMaoDaVelhice(a, 75, 9);
		List<string> f76 = ParaVe(EntregasDaVelhice(() => AndarDaVelhice(MesComFolga, a)), a);
		AfirmarVe("(E4) O ANO SEGUINTE (75 -> 76): 'A velhice aperta', com 15% e 15%, UMA vez -- e nao o do fim da vida de novo",
			a.Idade == 76 && ContaVe(f76, aperta) == 1 && f76.Count(DaVelhice) == 1, $"{IdadeEscritaDaVelhice(a)} | {Ultimos(f76)}");
		List<string> f76b = ParaVe(EntregasDaVelhice(() => AIdadeMudou(a, 76)), a);
		AfirmarVe("(E6) ...e o gancho com a MESMA idade (76 -> 76: o admin que escreve a idade que o corpo ja tem) nao repete aviso nenhum",
			!f76b.Any(DaVelhice), Ultimos(f76b));

		// ---- (2026-12-03, o pedido 282) o aviso do auge de outra raca: o Saiyajin (80/120) cai 0,10 / 40 = 0,25% por ano ----
		string augeSaiyajin = "Você passou do auge da sua raça: o cabelo embranquece, o poder passa a cair "
							+ $"{0.25:0.####}% por ano até o fim da vida, os ganhos de BP caem 25% e todo custo de Ki fica 25% menor.";
		List<string> fSaiyajin;
		mesa.Bombeia(() => false, 200);
		ouvido.Looks.Clear();
		try
		{
			a.Ficha.Race = "Saiyan";
			IdadeNaMaoDaVelhice(a, 81);
			fSaiyajin = ParaVe(EntregasDaVelhice(() => AIdadeMudou(a, 80)), a);
		}
		finally
		{
			a.Ficha.Race = "Human";
			IdadeNaMaoDaVelhice(a, 76);
		}
		// o gancho que cruza o auge reapresenta o corpo: o PeerLook dele chega ao vizinho AQUI, e nao no meio da juventude (D3)
		mesa.Bombeia(() => LooksDoAnciao().Count > 0, 2000);
		AfirmarVe("(E7) O SAIYAJIN que passa do auge (80 -> 81, pelo gancho) ouve a queda de 0,25% por ano, UMA vez, e nada mais da velhice",
			ContaVe(fSaiyajin, augeSaiyajin) == 1 && fSaiyajin.Count(DaVelhice) == 1, Ultimos(fSaiyajin));

		// ---- a juventude: a idade que desce ----
		mesa.Bombeia(() => false, 200);
		ouvido.Looks.Clear();
		List<string> f18 = ParaVe(EntregasDaVelhice(() => PorIdade(a, 18)), a);
		bool voltou = mesa.Bombeia(() => LooksDoAnciao().Count > 0, 2000);
		AfirmarVe("(D3) A JUVENTUDE (76 -> 18) cruza o auge DESCENDO e reapresenta: o vizinho recebe o PeerLook do anciao SEM o bit 16",
			a.Idade == 18 && voltou && LooksDoAnciao().All(l => !CabeloBrancoVe(l.Marcas2)),
			$"{IdadeEscritaDaVelhice(a)}; looks {string.Join(",", LooksDoAnciao().Select(l => l.Marcas2))} {ouvido.Erro}");
		AfirmarVe("(E5) ...e a idade que DESCE nao avisa nada da velhice", !f18.Any(DaVelhice), Ultimos(f18));
	}

	// =====================================================================
	// F) O SORTEIO
	// =====================================================================
	private void SorteioDaVelhice(ServerPlayer a, ServerPlayer b)
	{
		GD.Print("[velhice] -- F) o sorteio de hora em hora, pelo tique de producao --");
		_valorDoDadoVe = 0.999;
		int consultasNoInicio = _chamadasDoDadoVe;
		int Consultas() => _chamadasDoDadoVe - consultasNoInicio;

		IdadeNaMaoDaVelhice(a, 74);
		a.MsDeVelhice = 500_000;
		a.VelhiceVistaEmMs = 123;
		AndarDaVelhice(20_000);
		AfirmarVe("(F1) ABAIXO DO LIFESPAN o relogio da velhice ZERA (74 anos com 500.000 ms guardados -> 0) e a vista apaga, sem consultar o dado",
			a.MsDeVelhice == 0 && a.VelhiceVistaEmMs == 0 && Consultas() == 0, IdadeEscritaDaVelhice(a));

		IdadeNaMaoDaVelhice(a, 75);
		AndarDaVelhice(20_000);
		AfirmarVe("(F2) A PRIMEIRA VISTA NAO SOMA: o primeiro tique que ve o corpo de 75 anota a vista e deixa o relogio em 0",
			a.MsDeVelhice == 0 && a.VelhiceVistaEmMs > 0, IdadeEscritaDaVelhice(a));
		AndarDaVelhice(20_000);
		AfirmarVe("(F3) ...e ENTRE TIQUES soma o relogio que andou: 20 s -> entre 20.000 e 25.000 ms",
			a.MsDeVelhice is >= 20_000 and <= 25_000, IdadeEscritaDaVelhice(a));
		long antesDoSalto = a.MsDeVelhice;
		AndarDaVelhice(10 * 60_000);
		AfirmarVe("(F4) O TETO DO PASSO: um salto de 10 min soma EXATAMENTE 60.000 ms (servidor parado nao e tempo no jogo)",
			a.MsDeVelhice - antesDoSalto == 60_000, $"{antesDoSalto} -> {a.MsDeVelhice}");
		// O PISO DO PASSO: a vista anotada 10 min no FUTURO e o relogio que volta (um reinicio que perdeu o adianto); o passo negativo
		// vira zero e nao desconta o que o corpo ja acumulou -- e a vista passa a ser o agora
		long antesDaVolta = a.MsDeVelhice;
		a.VelhiceVistaEmMs = RelogioDaIdadeMs() + 10 * 60_000;
		AndarDaVelhice(0);
		AfirmarVe("(F4b) O RELOGIO QUE VOLTA (a vista 10 min no futuro) nao desconta: o acumulado fica igual, e a vista volta pro agora",
			a.MsDeVelhice == antesDaVolta && a.VelhiceVistaEmMs > 0 && a.VelhiceVistaEmMs <= RelogioDaIdadeMs(),
			$"{antesDaVolta} -> {IdadeEscritaDaVelhice(a)}");
		AfirmarVe("(F5) ANTES DA HORA o dado nao e consultado nenhuma vez", Consultas() == 0, $"{Consultas()} consulta(s)");

		int c0 = Consultas();
		a.MsDeVelhice = 3_570_000;
		_valorDoDadoVe = 0.1001;
		AndarDaVelhice(40_000);
		AfirmarVe("(F6) NA HORA CHEIA o dado e consultado UMA vez e a hora e descontada (3.570.000 + 40 s -> ~10.000); 0,1001 aos 75 nao mata",
			Consultas() - c0 == 1 && !a.Ficha.dead && a.MsDeVelhice is >= 10_000 and <= 15_000,
			$"{Consultas() - c0} consulta(s), {IdadeEscritaDaVelhice(a)}");
		c0 = Consultas();
		a.MsDeVelhice = 3_570_000;
		_valorDoDadoVe = 0.10;
		AndarDaVelhice(40_000);
		AfirmarVe("(F7) O DADO E ESTRITO: exatamente 0,10 aos 75 (chance 10%) NAO mata",
			Consultas() - c0 == 1 && !a.Ficha.dead, $"{Consultas() - c0} consulta(s), {IdadeEscritaDaVelhice(a)}");
		c0 = Consultas();
		IdadeNaMaoDaVelhice(a, 76);
		a.MsDeVelhice = 3_570_000;
		_valorDoDadoVe = 0.1501;
		AndarDaVelhice(40_000);
		AfirmarVe("(F8) AOS 76 o limite e 0,15: o dado 0,1501 nao mata (o 0,1499 mata, na familia G)",
			Consultas() - c0 == 1 && !a.Ficha.dead, $"{Consultas() - c0} consulta(s), {IdadeEscritaDaVelhice(a)}");
		_valorDoDadoVe = 0.999;

		// ---- o bolso ----
		IdadeNaMaoDaVelhice(a, 75);
		ZoneKey zonaDeVolta = a.Zone;
		Vec2 posDeVolta = a.Pos;
		c0 = Consultas();
		a.MsDeVelhice = 3_590_000;
		_valorDoDadoVe = 0.0;
		bool noBolso = false, bolsoDeVerdade = false;
		try
		{
			MoverDaVelhice(a, ZonaDoSelo(b.Id), PosDoSelo);
			noBolso = true;
			bolsoDeVerdade = !LugarFisicoDe(a).Equals(a.Zone);
			AndarDaVelhice(40_000);
		}
		finally
		{
			_valorDoDadoVe = 0.999;
			if (noBolso) MoverDaVelhice(a, zonaDeVolta, posDeVolta);
		}
		AfirmarVe("(F9) NO BOLSO (passageiro de uma fusao) o tempo nao conta: a hora quase cheia fica parada, a vista apaga e o dado (no zero) nao e consultado",
			bolsoDeVerdade && a.MsDeVelhice == 3_590_000 && a.VelhiceVistaEmMs == 0 && Consultas() - c0 == 0 && !a.Ficha.dead,
			$"bolso {bolsoDeVerdade}, {Consultas() - c0} consulta(s), {IdadeEscritaDaVelhice(a)}");
		AndarDaVelhice(20_000);
		AfirmarVe("(F10) ...de volta ao proprio corpo no mundo, o primeiro tique so ve (o acumulado fica em 3.590.000)",
			a.MsDeVelhice == 3_590_000 && a.VelhiceVistaEmMs > 0 && Consultas() - c0 == 0, IdadeEscritaDaVelhice(a));
		AndarDaVelhice(20_000);
		AfirmarVe("(F11) ...e o seguinte fecha a hora e sorteia UMA vez",
			Consultas() - c0 == 1 && a.MsDeVelhice is >= 10_000 and <= 15_000 && !a.Ficha.dead, $"{Consultas() - c0} consulta(s), {IdadeEscritaDaVelhice(a)}");

		// ---- o NPC no mesmo tique ----
		var npc = new ServerPlayer
		{
			Id = _nextId++, Peer = null, Name = "Velho do povo", Race = "Human", Genero = "Male", Idade = 80,
			Zone = a.Zone, Pos = a.Pos + new Vec2(ZoneCollision.TileSize * 3, 0), Conta = "", LastInputMs = NowMs(),
			Ficha = new Fighter { Name = "Velho do povo", Race = "Human", BP = 1000, Idade = 80 },
			Livro = new Jandirus.Core.Skills.SkillBook(),
		};
		PorNoMundo(npc);
		_npcDaVelhice = npc;
		npc.MsDeVelhice = 3_700_000;
		a.MsDeVelhice = 3_590_000;
		c0 = Consultas();
		AndarDaVelhice(20_000);
		AfirmarVe("(F12) O NPC DE 80 ANOS com a hora cheia, no MESMO tique, nao e sorteado: uma consulta so (a do jogador), e o relogio do NPC parado",
			!EhJogador(npc) && Consultas() - c0 == 1 && npc.MsDeVelhice == 3_700_000 && !npc.Ficha.dead && a.MsDeVelhice < 3_590_000,
			$"{Consultas() - c0} consulta(s); NPC {IdadeEscritaDaVelhice(npc)}; jogador {IdadeEscritaDaVelhice(a)}");
		RemoverNpc(npc);
		_npcDaVelhice = null;
	}

	// =====================================================================
	// G) A MORTE E O ENMA
	// =====================================================================
	private void MorteEEnmaDaVelhice(ServerPlayer a, ServerPlayer b)
	{
		GD.Print("[velhice] -- G) a morte de velhice, o Enma, o morto sem os debuffs e a volta a vida --");
		IdadeNaMaoDaVelhice(a, 75);
		a.MsDeVelhice = 3_570_000;
		int c0 = _chamadasDoDadoVe;
		bool? marcaNoGancho = null;
		Action<CombatState>? ganchoDeAntes = a.Combate.AoMorrer;
		a.Combate.AoMorrer = cs => { marcaNoGancho = a.Ficha.aged_out; ganchoDeAntes?.Invoke(cs); };
		List<(int Para, string Autor, string Texto)> morte;
		_valorDoDadoVe = 0.0999;
		try { morte = EntregasDaVelhice(() => AndarDaVelhice(40_000)); }
		finally
		{
			a.Combate.AoMorrer = ganchoDeAntes;
			_valorDoDadoVe = 0.999;
		}
		AfirmarVe("(G1) O DADO 0,0999 AOS 75 MATA DE VELHICE pelo tique: morto, `aged_out`, uma consulta -- e a marca ja estava la quando o gancho da morte rodou",
			a.Ficha.dead && a.Ficha.aged_out && _chamadasDoDadoVe - c0 == 1 && marcaNoGancho == true,
			$"{IdadeEscritaDaVelhice(a)}, aged_out={a.Ficha.aged_out}, marca no gancho={marcaNoGancho}, {_chamadasDoDadoVe - c0} consulta(s)");
		List<string> doMorto = ParaVe(morte, a), doVizinho = ParaVe(morte, b);
		string anuncio = $"{a.Name} morre de velhice.";
		AfirmarVe("(G2) AS DUAS FRASES: o morto ouve 'seu corpo enfim cede ao tempo.' e o vizinho, '<nome> morre de velhice.' -- cada um so a sua",
			ContaVe(doMorto, "seu corpo enfim cede ao tempo.") == 1 && ContaVe(doVizinho, anuncio) == 1
			&& !doMorto.Contains(anuncio) && !doVizinho.Contains("seu corpo enfim cede ao tempo."),
			$"morto: {Ultimos(doMorto)} || vizinho: {Ultimos(doVizinho)}");
		AfirmarVe("(G3) ...e e uma morte como toda morte: a frase do funil e o relogio da viagem pro Outro Mundo armado",
			doMorto.Any(f => f.StartsWith("você morre.", StringComparison.Ordinal)) && a.RelogioDaMorte > 0, $"relogio da morte {a.RelogioDaMorte}");

		// ---- o Enma ----
		string ampulheta = "Enma Daioh: \"Sua ampulheta virou pela última vez -- morte de velhice não tem volta. Restam dois caminhos a essa alma: "
						 + "reencarnar, ou um passe pra visitar os vivos como morto.\"";
		EnmaNoChaoDaVelhice(a, 1);
		a.Ficha.Zeni = 1_000_000_000;
		List<string> ouviu = ParaVe(EntregasDaVelhice(() => Verbo(a, "enma_ouvir", "")), a);
		AfirmarVe("(G4) NA MESA DO ENMA o morto de velhice ouve a fala nova, palavra por palavra: os dois caminhos que restam",
			ContaVe(ouviu, ampulheta) == 1, Ultimos(ouviu));
		List<string> pediu = ParaVe(EntregasDaVelhice(() => Verbo(a, "enma_reviver", "")), a);
		AfirmarVe("(G5) ...e o 'Voltar a vida' o recusa: continua morto e o zeni fica todo",
			a.Ficha.dead && a.Ficha.Zeni == 1_000_000_000 && pediu.Count > 0, $"morto={a.Ficha.dead}, zeni {a.Ficha.Zeni:N0} | {Ultimos(pediu)}");
		bool karmaLimpo = b.Karma >= 0;
		b.Combate.Morrer(ignorarSeguro: true);
		EnmaNoChaoDaVelhice(b, 2);
		List<string> comum = ParaVe(EntregasDaVelhice(() => Verbo(b, "enma_ouvir", "")), b);
		AfirmarVe("(G6) CONTROLE: o morto COMUM na mesma mesa NAO ouve a fala da ampulheta (ouve o preco)",
			karmaLimpo && b.Ficha.dead && !b.Ficha.aged_out && !comum.Contains(ampulheta)
			&& comum.Any(f => f.StartsWith("Enma Daioh lê a sua ficha", StringComparison.Ordinal)),
			$"karma {b.Karma}, morto={b.Ficha.dead} | {Ultimos(comum)}");
		Restaurar(b, reviver: true);

		// ---- o morto sem os debuffs ----
		a.Ficha.PowerLevel();
		(int marcas, _) = MarcasDaVelhice(a);
		AfirmarVe("(G7) O MORTO PERDE OS DEBUFFS: `AgeDiv` 1, ganho 1 -- e fica com o Ki de 0,5625 e o cabelo branco",
			a.Ficha.AgeDiv == 1 && a.Ficha.GanhoDaIdade == 1 && PertoVe(a.Ficha.FatorDeKiDoEstado, 0.5625) && CabeloBrancoVe(marcas),
			$"AgeDiv {a.Ficha.AgeDiv:0.######}, ganho {a.Ficha.GanhoDaIdade}, Ki {a.Ficha.FatorDeKiDoEstado}, marcas2 {marcas}");
		c0 = _chamadasDoDadoVe;
		a.MsDeVelhice = 2_000_000;
		AndarDaVelhice(37 * 60_000, a);
		AfirmarVe("(G8) ...o relogio da idade dele PARA (37 min e o mes nao corre) e o da velhice ZERA, sem sorteio",
			a.Idade == 75 && a.MesesDaIdade == 0 && a.MsDeVelhice == 0 && _chamadasDoDadoVe - c0 == 0, IdadeEscritaDaVelhice(a));
		List<string> calado = ParaVe(EntregasDaVelhice(() => AIdadeMudou(a, 74)), a);
		AfirmarVe("(G9) ...e o morto nao ouve aviso de velhice (o gancho de 74 -> 75, que no vivo diz o fim da vida, no morto e mudo)",
			!calado.Any(f => f.StartsWith("Você chegou ao fim da vida", StringComparison.Ordinal)), Ultimos(calado));

		// ---- de volta a vida ----
		a.Combate.Reviver();
		a.RelogioDaMorte = 0;
		a.Ficha.aged_out = false;   // palco: a volta direta, sem porta; a marca nao e o que se mede daqui pra frente
		a.Ficha.PowerLevel();
		AfirmarVe("(G10) DE VOLTA A VIDA (pelo `Combate.Reviver`) os debuffs voltam: `AgeDiv` 0,90, ganho 0,75, Ki 0,75",
			!a.Ficha.dead && PertoVe(a.Ficha.AgeDiv, 0.90) && PertoVe(a.Ficha.GanhoDaIdade, 0.75) && PertoVe(a.Ficha.FatorDeKiDoEstado, 0.75),
			$"AgeDiv {a.Ficha.AgeDiv:0.######}, ganho {a.Ficha.GanhoDaIdade}, Ki {a.Ficha.FatorDeKiDoEstado}");

		// ---- o limite dos 76 ----
		IdadeNaMaoDaVelhice(a, 76);
		// (medido em 2026-12-02, a rodada ap1: sem este tique a regua lia 0 consulta e 3.570.000 ms) o morto zerou a VISTA do sorteio, e o
		// primeiro tique que ve o revivido nao soma nada: so o seguinte soma os 40 s
		AndarDaVelhice(0);
		a.MsDeVelhice = 3_570_000;
		c0 = _chamadasDoDadoVe;
		_valorDoDadoVe = 0.1499;
		try { AndarDaVelhice(40_000); }
		finally { _valorDoDadoVe = 0.999; }
		AfirmarVe("(G11) AOS 76 o dado 0,1499 MATA (a chance subiu pra 15%; aos 75 ele viveria)",
			a.Ficha.dead && a.Ficha.aged_out && _chamadasDoDadoVe - c0 == 1, $"{IdadeEscritaDaVelhice(a)}, {_chamadasDoDadoVe - c0} consulta(s)");
		a.Combate.Reviver();
		a.RelogioDaMorte = 0;
		a.Ficha.aged_out = false;
		a.Ficha.PowerLevel();
	}

	// =====================================================================
	// H) O FIO
	// =====================================================================
	private void FioDaVelhice(MesaDeClientesCrus mesa, ClienteCruDeTeste[] c, ServerPlayer a, ServerPlayer b)
	{
		GD.Print("[velhice] -- H) o fio: o `IdadeMult` da ficha lenta, pelo leitor de producao --");
		bool Chegou(ClienteCruDeTeste cli, int antes) => mesa.Bombeia(() => cli.FichasLentas > antes, 3000);

		int na = c[0].FichasLentas;
		a.SigAtributos = "";
		MandarAtributos(a);
		bool velhoChegou = Chegou(c[0], na);
		AfirmarVe("(H1) O VELHO VIVO (76) le 0,75 no `IdadeMult` da ficha lenta",
			velhoChegou && c[0].UltimaFicha is { Idade: 76 } fa && PertoVe(fa.IdadeMult, 0.75, 1e-6),
			$"chegou={velhoChegou}, idade {c[0].UltimaFicha?.Idade}, IdadeMult {c[0].UltimaFicha?.IdadeMult}");
		int nb = c[1].FichasLentas;
		b.SigAtributos = "";
		MandarAtributos(b);
		bool jovemChegou = Chegou(c[1], nb);
		AfirmarVe("(H2) O JOVEM (18) le 1",
			jovemChegou && c[1].UltimaFicha is { Idade: 18 } fb && fb.IdadeMult == 1,
			$"chegou={jovemChegou}, idade {c[1].UltimaFicha?.Idade}, IdadeMult {c[1].UltimaFicha?.IdadeMult}");

		// O PEDACO DA ASSINATURA: com o ganho de zona em zero o `GanhoDeTreino` sai 0 vivo ou morto, e a morte (o `dead` escrito a mao, sem
		// porta) so muda o `IdadeMult` na ficha lenta -- se ele nao estivesse na assinatura, o pacote nao sairia.
		double zonaDeAntes = a.Ficha.zoneGainMult;
		try
		{
			a.Ficha.zoneGainMult = 0;
			a.SigAtributos = "";
			int n0 = c[0].FichasLentas;
			MandarAtributos(a);
			bool base0 = Chegou(c[0], n0);
			int n1 = c[0].FichasLentas;
			a.Ficha.dead = true;
			MandarAtributos(a);
			bool mortoChegou = Chegou(c[0], n1);
			AfirmarVe("(H3) O VELHO MORTO le 1 -- e so o `IdadeMult` mudou na ficha, e ela saiu (o pedaco dele na assinatura)",
				base0 && mortoChegou && c[0].UltimaFicha is { } fm && fm.IdadeMult == 1 && fm.GanhoDeTreino == 0,
				$"base={base0}, morto chegou={mortoChegou}, IdadeMult {c[0].UltimaFicha?.IdadeMult}, ganho {c[0].UltimaFicha?.GanhoDeTreino}");
		}
		finally
		{
			a.Ficha.dead = false;
			a.Ficha.zoneGainMult = zonaDeAntes;
			a.SigAtributos = "";
		}
	}

	// =====================================================================
	// I) O LOGIN
	// =====================================================================
	private void LoginDaVelhice(MesaDeClientesCrus mesa, ClienteCruDeTeste cli, string conta, ServerPlayer a)
	{
		GD.Print("[velhice] -- I) o login: o relogio da velhice no disco, a hora fora que nao sorteia, os avisos depois da data --");
		IdadeNaMaoDaVelhice(a, 74);
		a.IdadeContadaAteMs = RelogioDaIdadeMs();
		a.MsDeVelhice = 3_700_000;
		bool saiu = mesa.SaiDoJogo(cli, conta);
		CharacterSave? salvo = mesa.NoDisco(conta);
		AfirmarVe("(I1) A SAIDA GRAVA o relogio da velhice (3.700.000 ms, a hora ja cheia) no save",
			saiu && salvo is { MsDeVelhice: 3_700_000, Idade: 74 }, $"saiu={saiu}, save {salvo?.Idade} anos, velhice {salvo?.MsDeVelhice}");

		AdiantoDaIdadeDeTeste += 6 * 3_600_000 + 10 * 60_000;   // um ano e um pedaco de mes
		int c0 = _chamadasDoDadoVe;
		_valorDoDadoVe = 0.0;
		ServerPlayer? deVolta = null;
		List<(int Para, string Autor, string Texto)> entrada;
		try { entrada = EntregasDaVelhice(() => deVolta = mesa.EntraNoMundo(cli, conta, "Anciao")); }
		finally { _valorDoDadoVe = 0.999; }
		AfirmarVe("(I2) O LOGIN DO VELHO com a hora cheia NAO sorteia nem mata, e o tempo fora NAO soma no relogio da velhice (3.700.000, lido do disco)",
			deVolta != null && !deVolta.Ficha.dead && _chamadasDoDadoVe - c0 == 0 && deVolta.MsDeVelhice == 3_700_000 && deVolta.VelhiceVistaEmMs == 0,
			$"{IdadeEscritaDaVelhice(deVolta)}, {_chamadasDoDadoVe - c0} consulta(s)");
		List<string> falas = ParaVe(entrada, deVolta);
		// (2026-12-03, o pedido 282) 10% (1 - 0,90); era 12,5
		string fimDaVida = "Você chegou ao fim da vida da sua raça: a cada hora no jogo há 10% de chance de morrer de velhice, e o seu poder está "
						 + $"{10:0.#}% menor. Só a juventude das Esferas do Dragão desfaz.";
		int iData = falas.FindIndex(f => f.StartsWith("Hoje é ", StringComparison.Ordinal));
		int iAno = falas.IndexOf("Um ano se passou enquanto você esteve fora: você tem 75 anos agora.");
		int iFim = falas.IndexOf(fimDaVida);
		AfirmarVe("(I3) ...e ouve, NESTA ordem, a data, o ano que passou (74 -> 75) e o aviso do fim da vida -- este UMA vez, e sem 'Você faz 75 anos.'",
			deVolta is { Idade: 75 } && iData >= 0 && iAno > iData && iFim > iAno && ContaVe(falas, fimDaVida) == 1
			&& !falas.Contains("Você faz 75 anos."),
			$"{IdadeEscritaDaVelhice(deVolta)} | {Ultimos(falas)}");
	}
}
