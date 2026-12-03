using Godot;
using Jandirus.Core.Npc;
using Jandirus.Core.Stats;
using Jandirus.Core.World;
using Jandirus.Net;

namespace Jandirus.Server;

/// <summary>
/// BANCADA `--idadecopiasteste` -- A IDADE NOS CORPOS QUE NASCEM DE OUTRO (2026-12-02, o pedido 281). O dono: *"faca com q o personagem
/// envelheca 1 ano a cada 6h ingame"*, *"ao atingir o lifespan ... ele vai sofrendo um debuff no bp"* e *"enquanto morto ele perde os
/// debuffs de idade"*. Com a idade andando de verdade, todo corpo que nasce com a idade (ou o poder) de outro tem de levar a idade certa e
/// sentir o peso do lifespan UMA vez so -- e o corpo de fabrica (NPC, companheiro, espirito, guardiao) nunca nasce alem da vida da raca.
///
/// Cada fabrica e chamada pela funcao de PRODUCAO que cria o corpo (`CriarClone`, `CriarSplitformG12`, `CriarSimulacao`,
/// `ErguerOGuardiaoDoMajin`, `CriarCompanheiro`, `NascerOEspirito`, `SorteioDeNpc.Sortear`). Os DONOS sao corpos forjados aqui (a ficha
/// pela porta de nascimento, `Birth.Nascer`), com a idade escrita nos dois campos e, no morto, o `Ficha.dead` ligado -- as fabricas so leem
/// a ficha do dono. Tres donos Humanos pra cada fabrica que copia o dono: o JOVEM de 18 (o controle), o VELHO VIVO de 80 (cinco anos alem
/// do lifespan de 75: peso 0,65) e o VELHO MORTO de 80 (conta a idade como 50, o auge). (2026-12-03, o pedido 282) E um quarto, o MADURO
/// VIVO de 60 -- entre o auge (50) e o lifespan (75), na queda lenta: 1 - 0,004 x 10 = 0,96 --, nas fabricas que copiam o expresso: a prova
/// de que a copia tira do expresso a velhice INTEIRA (`ExpressoSemAVelhice`), e nao so o peso do lifespan (que aos 60 e 1).
///
///   P. O PALCO: os quatro donos e o efeito da idade na ficha de cada um (a medida de onde as copias partem).
///   A. O REFLEXO DA MENTE (`CriarClone` -> `EspelharODono`): a idade da copia e o BP = expresso SEM a velhice.
///   B. A LEMBRANCA DE UM JOGADOR SEM FOTO DO PODER (o ramo `lembranca` do `CriarClone`): o mesmo BP sem a velhice.
///   C. A COPIA DO SPLIT FORM (`CriarSplitformG12`): a idade da copia e o BP = metade do expresso sem a velhice.
///   D. A SIMULACAO (`CriarSimulacao`): a idade da copia.
///   E. O GUARDIAO DO MAJIN (`ErguerOGuardiaoDoMajin`): no maximo o auge da ficha dele (raca vazia: 100), sem o cabelo branco.
///   F. O COMPANHEIRO (`CriarCompanheiro`): o Saibaman nasce com 10 (o auge dele), o resto com 25.
///   G. O ESPIRITO DO CARGO (`NascerOEspirito`): 30 anos.
///   H. O NPC SORTEADO (`SorteioDeNpc.Sortear`): o Saibaman nasce no auge (10); o Humano entre 25 e 50, como antes.
///
/// Os numeros esperados sao escritos a mao (Humano: auge 50, lifespan 75; aos 80 a velhice vale 0,65 -- 1 - (0,10 + 5 x 0,05) -- e aos 60,
/// 0,96; desde 2026-12-03, o pedido 282, a curva antiga do velho, que aos 80 valia 0,96484375, nao entra mais).
/// </summary>
public sealed partial class GameServer
{
	private bool _rodandoDasCopias, _jaRodouDasCopias;
	private int _okIc, _falhasIc;

	private void AfirmarIc(string nome, bool cond, string detalhe = "")
	{
		if (cond) { _okIc++; GD.Print($"[idadecopias]   OK    {nome}" + (detalhe.Length > 0 ? $"   [{detalhe}]" : "")); }
		else { _falhasIc++; GD.PrintErr($"[idadecopias]   FALHA {nome}   [{detalhe}]"); }
	}

	/// <summary>`a` igual a `b` com a folga do ponto flutuante (relativa, 1e-9) -- nenhuma folga de regra.</summary>
	private static bool IgualIc(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));

	/// <summary>
	/// UM DONO DE BANCADA: a ficha pela porta de nascimento, a raca, o BP e a idade escritos nos dois campos (o corpo e a ficha), o tanque
	/// cheio e a conta de poder feita -- e, no morto, o `Ficha.dead` ligado antes da conta (o que as fabricas leem do morto e so a ficha).
	/// </summary>
	private ServerPlayer ForjarDonoIc(string nome, string raca, int idade, bool morto, double bp = 100_000)
	{
		ZoneKey terra = ZoneKey.Premade("Earth");
		var novo = new ServerPlayer
		{
			Id = _nextId++,
			Peer = null,
			Name = nome,
			Race = raca,
			Class = "Normal",
			Genero = "Male",
			Idade = idade,
			Zone = terra,
			Pos = PontoDeNascimento(terra),
			Ficha = _racas != null
				? Jandirus.Core.Races.Birth.Nascer(_racas, raca, "", new Random(281), nome)
				: new Fighter { Race = raca },
			Livro = new Jandirus.Core.Skills.SkillBook(),
		};
		novo.Ficha.Race = raca;
		novo.Ficha.Class = "Normal";
		novo.Ficha.BP = bp;
		novo.Ficha.Idade = idade;
		PorNoMundo(novo);
		novo.Ficha.Ki = novo.Ficha.MaxKi;
		novo.Ficha.dead = morto;
		novo.Ficha.PowerLevel();
		return novo;
	}

	/// <summary>
	/// O BIT 4 (valor 16) DO SEGUNDO BYTE DE MARCAS do `S2C.PeerLook` deste corpo -- o cabelo branco --, lido como o cliente le (a mesma
	/// sequencia da `--filhosteste`), e quantos bytes sobraram depois dele (zero = o leitor esta alinhado com o escritor).
	/// </summary>
	private (bool Branco, int Sobra) CabeloNoPacoteIc(ServerPlayer p)
	{
		var fio = new LiteNetLib.Utils.NetDataReader(PacoteDeAparencia(p).CopyData());
		fio.GetByte();
		fio.GetInt(); fio.GetString(Protocol.MaxNomeNoFio); fio.GetString(24); fio.GetString(8);
		fio.GetAppearance();
		fio.GetByte(); fio.GetByte(); fio.GetString(120);
		return ((fio.GetByte() & 16) != 0, fio.AvailableBytes);
	}

	/// <summary>Tira do mundo um corpo que a bancada criou, pela porta de desfazer da fabrica dele quando ela tem uma.</summary>
	private void TirarCorpoIc(ServerPlayer p)
	{
		if (_splitformsG12.ContainsKey(p.Id)) { DesfazerSplitformG12(p.Id); return; }
		if (_companheiros.ContainsKey(p.Id)) { RecolherCompanheiro(p.Id, null); return; }
		if (_players.ContainsKey(p.Id)) RemoverNpc(p);
	}

	public void RodarBancadaDasCopiasDaIdade(int porta)
	{
		if (_rodandoDasCopias || _jaRodouDasCopias) return;
		_rodandoDasCopias = _jaRodouDasCopias = true;
		_okIc = _falhasIc = 0;
		GD.Print($"[idadecopias] ================ A IDADE NOS CORPOS QUE NASCEM DE OUTRO (pedido 281, porta {porta}) ================");

		// a ordem importa na volta: as copias saem antes dos donos (o desfazer da copia do Split Form recalcula o dono dela)
		var copias = new List<ServerPlayer>();
		var donos = new List<ServerPlayer>();
		try
		{
			// ============================================================ P) o palco
			GD.Print("[idadecopias] -- P) os donos Humanos: o jovem de 18, o maduro vivo de 60, o velho vivo de 80 e o velho morto de 80 --");
			ServerPlayer jovem = ForjarDonoIc("Jovem", "Human", 18, morto: false);
			ServerPlayer velho = ForjarDonoIc("Velho", "Human", 80, morto: false);
			ServerPlayer morto = ForjarDonoIc("Morto", "Human", 80, morto: true);
			ServerPlayer maduro = ForjarDonoIc("Maduro", "Human", 60, morto: false);
			donos.AddRange([jovem, velho, morto, maduro]);
			Fighter fj = jovem.Ficha, fv = velho.Ficha, fm = morto.Ficha, f6 = maduro.Ficha;
			// O EFEITO DA IDADE EM CADA DONO, escrito a mao: 18 -> a curva do crescimento (r = 18/25: 0,9804); 80 vivo -> o peso de cinco anos
			// alem do lifespan (1 - 0,10 - 5 x 0,05 = 0,65) e mais nada (2026-12-03, o pedido 282: a curva da descida, 0,96484375, saiu); 80
			// morto -> conta como 50: 1; 60 vivo -> a queda lenta, 1 - 0,10 / 25 x 10 = 0,96
			AfirmarIc("(P1) PRECONDICAO: os donos nasceram Humanos e a idade pesa na ficha como a mao conta (18: 0,9804; 80 vivo: 0,65; 80 morto: 1)",
				fj.Race == "Human" && fv.Race == "Human" && fm.Race == "Human" && !fv.dead && fm.dead
				&& IgualIc(fj.AgeDiv, 0.9804) && IgualIc(fv.AgeDiv, 0.65) && IgualIc(fm.AgeDiv, 1)
				&& fj.expressedBP > 10 && fv.expressedBP > 10 && fm.expressedBP > 10,
				$"AgeDiv {fj.AgeDiv:0.######} / {fv.AgeDiv:0.######} / {fm.AgeDiv:0.######}; expresso {fj.expressedBP:0} / {fv.expressedBP:0} / {fm.expressedBP:0}");
			AfirmarIc("(P2) PRECONDICAO: o MADURO de 60 nasceu Humano, vivo, e a queda lenta pesa nele: AgeDiv 0,96",
				f6.Race == "Human" && !f6.dead && IgualIc(f6.Idade, 60) && IgualIc(f6.AgeDiv, 0.96) && f6.expressedBP > 10,
				$"idade {f6.Idade}, AgeDiv {f6.AgeDiv:0.######}, expresso {f6.expressedBP:0}");

			// ============================================================ A) o reflexo da Mente
			GD.Print("[idadecopias] -- A) o reflexo da Mente (`CriarClone` -> `EspelharODono`) --");
			double ej = fj.expressedBP;
			ServerPlayer rj = CriarClone(jovem, jovem.Zone);
			copias.Add(rj);
			double ev = fv.expressedBP;
			ServerPlayer rv = CriarClone(velho, velho.Zone);
			copias.Add(rv);
			double em = fm.expressedBP;
			ServerPlayer rm = CriarClone(morto, morto.Zone);
			copias.Add(rm);
			AfirmarIc("(A1) CONTROLE: o reflexo do JOVEM sai como saia -- 18 anos e o BP = o expresso dele, inteiro",
				IgualIc(rj.Ficha.Idade, 18) && IgualIc(rj.Ficha.BP, ej) && IgualIc(rj.Ficha.AgeDiv, 0.9804),
				$"idade {rj.Ficha.Idade}, BP {rj.Ficha.BP:0} (expresso do dono {ej:0}), AgeDiv {rj.Ficha.AgeDiv:0.######}");
			AfirmarIc("(A2) O REFLEXO DO VELHO VIVO tem a idade dele (80) e o BP = o expresso dele SEM a velhice (/ 0,65)",
				IgualIc(rv.Ficha.Idade, 80) && IgualIc(rv.Ficha.BP, ev / 0.65),
				$"idade {rv.Ficha.Idade}, BP {rv.Ficha.BP:0} -- esperado {ev / 0.65:0} (expresso do dono {ev:0})");
			// o reflexo vivo de 80 sente a velhice pela propria idade: BP x AgeDiv = expresso / 0,65 x 0,65 = o expresso do dono, x 1
			// (2026-12-03, o pedido 282: era x 0,96484375, a curva antiga que a copia nao tirava) -- com o BP cheio (o expresso do dono)
			// daria expresso x 0,65 (a velhice duas vezes)
			double pesoDoReflexo = rv.Ficha.BP * rv.Ficha.AgeDiv / Math.Max(ev, 1);
			AfirmarIc("(A3) A VELHICE ENTRA UMA VEZ SO no reflexo do velho: AgeDiv 0,65 e BP x AgeDiv = o expresso do dono, x 1",
				IgualIc(rv.Ficha.AgeDiv, 0.65) && IgualIc(pesoDoReflexo, 1),
				$"AgeDiv {rv.Ficha.AgeDiv:0.######}, BP x AgeDiv / expresso = {pesoDoReflexo:0.######}");
			// (2026-12-03, o pedido 282) o MADURO de 60: a velhice dele e so a queda lenta (0,96), que o peso do lifespan nao ve (1 aos 60) --
			// o reflexo leva expresso / 0,96, e BP x AgeDiv = expresso / 0,96 x 0,96 = o expresso do dono
			double e6 = f6.expressedBP;
			ServerPlayer r6 = CriarClone(maduro, maduro.Zone);
			copias.Add(r6);
			double pesoDoReflexo6 = r6.Ficha.BP * r6.Ficha.AgeDiv / Math.Max(e6, 1);
			AfirmarIc("(A7) O REFLEXO DO MADURO VIVO (60) tem a idade dele e o BP = o expresso / 0,96 (a velhice INTEIRA sai, nao so a do lifespan)",
				IgualIc(r6.Ficha.Idade, 60) && IgualIc(r6.Ficha.BP, e6 / 0.96),
				$"idade {r6.Ficha.Idade}, BP {r6.Ficha.BP:0} -- esperado {e6 / 0.96:0} (expresso do dono {e6:0})");
			AfirmarIc("(A8) ...e a queda lenta entra UMA VEZ SO nele: AgeDiv 0,96 e BP x AgeDiv = o expresso do dono, x 1",
				IgualIc(r6.Ficha.AgeDiv, 0.96) && IgualIc(pesoDoReflexo6, 1),
				$"AgeDiv {r6.Ficha.AgeDiv:0.######}, BP x AgeDiv / expresso = {pesoDoReflexo6:0.######}");
			AfirmarIc("(A4) O REFLEXO DO MORTO conta a idade como ele (no maximo o auge, 50): AgeDiv 1 e o BP = o expresso inteiro -- o poder dele nao e esmagado",
				IgualIc(rm.Ficha.Idade, 50) && IgualIc(rm.Ficha.BP, em) && IgualIc(rm.Ficha.AgeDiv, 1) && !rm.Ficha.dead,
				$"idade {rm.Ficha.Idade}, BP {rm.Ficha.BP:0} (expresso do dono {em:0}), AgeDiv {rm.Ficha.AgeDiv:0.######}, morto {rm.Ficha.dead}");
			(bool Branco, int Sobra) cabeloRv = CabeloNoPacoteIc(rv), cabeloRj = CabeloNoPacoteIc(rj);
			AfirmarIc("(A5) CONTROLE DO LEITOR DO CABELO: o pacote do reflexo do velho (80) leva o bit do cabelo branco e o do jovem nao, sem sobrar byte",
				cabeloRv is { Branco: true, Sobra: 0 } && cabeloRj is { Branco: false, Sobra: 0 },
				$"velho {cabeloRv}, jovem {cabeloRj}");
			(bool Branco, int Sobra) cabeloRm = CabeloNoPacoteIc(rm);
			AfirmarIc("(A6) O REFLEXO DO MORTO de 80 sai de CABELO BRANCO, como ele: o corpo leva a idade inteira (80) e a ficha, o auge (50)",
				cabeloRm is { Branco: true, Sobra: 0 } && rm.Idade == 80 && IgualIc(rm.Ficha.Idade, 50),
				$"morto {cabeloRm}, idade do corpo {rm.Idade}, da ficha {rm.Ficha.Idade}");

			// ============================================================ B) a lembranca
			GD.Print("[idadecopias] -- B) a lembranca de um jogador sem foto do poder (o ramo `lembranca` do `CriarClone`) --");
			Jandirus.Core.Social.Conhecido SemFoto() => new() { Nome = "Lembrado", PoderVisto = 0 };
			ej = fj.expressedBP;
			ServerPlayer lj = CriarClone(jovem, jovem.Zone, SemFoto());
			copias.Add(lj);
			ev = fv.expressedBP;
			ServerPlayer lv = CriarClone(velho, velho.Zone, SemFoto());
			copias.Add(lv);
			em = fm.expressedBP;
			ServerPlayer lm = CriarClone(morto, morto.Zone, SemFoto());
			copias.Add(lm);
			ServerPlayer lf = CriarClone(velho, velho.Zone, new Jandirus.Core.Social.Conhecido { Nome = "Fotografado", PoderVisto = 12_345 });
			copias.Add(lf);
			AfirmarIc("(B1) CONTROLE: a lembranca com a FOTO do poder leva a foto (12.345), e nao o poder do dono",
				IgualIc(lf.Ficha.BP, 12_345), $"BP {lf.Ficha.BP:0}");
			AfirmarIc("(B2) CONTROLE: sem a foto, a lembranca do JOVEM leva o expresso dele, inteiro",
				IgualIc(lj.Ficha.BP, ej) && IgualIc(lj.Ficha.Idade, 18), $"BP {lj.Ficha.BP:0} (expresso {ej:0}), idade {lj.Ficha.Idade}");
			AfirmarIc("(B3) SEM A FOTO, A LEMBRANCA DO VELHO VIVO leva o expresso dele SEM a velhice (/ 0,65), com a idade dele (80)",
				IgualIc(lv.Ficha.BP, ev / 0.65) && IgualIc(lv.Ficha.Idade, 80),
				$"BP {lv.Ficha.BP:0} -- esperado {ev / 0.65:0} (expresso {ev:0}), idade {lv.Ficha.Idade}");
			AfirmarIc("(B4) ...e a do MORTO leva o expresso inteiro, com a idade dele contada como o auge (50)",
				IgualIc(lm.Ficha.BP, em) && IgualIc(lm.Ficha.Idade, 50), $"BP {lm.Ficha.BP:0} (expresso {em:0}), idade {lm.Ficha.Idade}");
			// (2026-12-03, o pedido 282) a do MADURO de 60: expresso / 0,96, e BP x AgeDiv = o expresso dele
			double e6b = f6.expressedBP;
			ServerPlayer l6 = CriarClone(maduro, maduro.Zone, SemFoto());
			copias.Add(l6);
			AfirmarIc("(B5) ...e a do MADURO VIVO (60) leva o expresso / 0,96, com a idade dele (60): BP x AgeDiv = o expresso do dono",
				IgualIc(l6.Ficha.BP, e6b / 0.96) && IgualIc(l6.Ficha.Idade, 60) && IgualIc(l6.Ficha.BP * l6.Ficha.AgeDiv, e6b),
				$"BP {l6.Ficha.BP:0} -- esperado {e6b / 0.96:0} (expresso {e6b:0}), idade {l6.Ficha.Idade}, AgeDiv {l6.Ficha.AgeDiv:0.######}");

			// ============================================================ C) a copia do Split Form
			GD.Print("[idadecopias] -- C) a copia do Split Form (`CriarSplitformG12`) --");
			ej = fj.expressedBP;
			ServerPlayer sj = CriarSplitformG12(jovem);
			copias.Add(sj);
			ev = fv.expressedBP;
			ServerPlayer sv = CriarSplitformG12(velho);
			copias.Add(sv);
			em = fm.expressedBP;
			ServerPlayer sm = CriarSplitformG12(morto);
			copias.Add(sm);
			AfirmarIc("(C1) CONTROLE: a copia do JOVEM sai como saia -- 18 anos e metade do expresso dele (`z.BP = expressedBP/2`)",
				IgualIc(sj.Ficha.Idade, 18) && IgualIc(sj.Ficha.BP, ej / 2), $"idade {sj.Ficha.Idade}, BP {sj.Ficha.BP:0} (expresso {ej:0})");
			AfirmarIc("(C2) A COPIA DO VELHO VIVO tem a idade dele (80) e metade do expresso SEM a velhice (/ 0,65 / 2 = / 1,3)",
				IgualIc(sv.Ficha.Idade, 80) && IgualIc(sv.Ficha.BP, ev / 1.3),
				$"idade {sv.Ficha.Idade}, BP {sv.Ficha.BP:0} -- esperado {ev / 1.3:0} (expresso {ev:0})");
			AfirmarIc("(C3) A COPIA DO MORTO conta a idade como ele (50): AgeDiv 1 e metade do expresso inteiro",
				IgualIc(sm.Ficha.Idade, 50) && IgualIc(sm.Ficha.BP, em / 2) && IgualIc(sm.Ficha.AgeDiv, 1),
				$"idade {sm.Ficha.Idade}, BP {sm.Ficha.BP:0} (expresso {em:0}), AgeDiv {sm.Ficha.AgeDiv:0.######}");
			// (2026-12-03, o pedido 282) a do MADURO de 60: metade do expresso / 0,96 = expresso / 1,92; BP x AgeDiv = metade do expresso
			double e6c = f6.expressedBP;
			ServerPlayer s6 = CriarSplitformG12(maduro);
			copias.Add(s6);
			AfirmarIc("(C4) A COPIA DO MADURO VIVO (60) tem a idade dele e metade do expresso SEM a velhice (/ 0,96 / 2 = / 1,92)",
				IgualIc(s6.Ficha.Idade, 60) && IgualIc(s6.Ficha.BP, e6c / 1.92) && IgualIc(s6.Ficha.BP * s6.Ficha.AgeDiv, e6c / 2),
				$"idade {s6.Ficha.Idade}, BP {s6.Ficha.BP:0} -- esperado {e6c / 1.92:0} (expresso {e6c:0}), AgeDiv {s6.Ficha.AgeDiv:0.######}");

			// ============================================================ D) a simulacao
			GD.Print("[idadecopias] -- D) a simulacao (`CriarSimulacao`) --");
			ServerPlayer SimularIc(ServerPlayer dono)
			{
				var maquina = new Obra { Id = 281_004, Tipo = "Simulator", X = dono.Pos.X, Y = dono.Pos.Y };
				ServerPlayer sim = CriarSimulacao(dono, maquina, Jandirus.Core.Tech.Simulador.TetoDeFabrica);
				copias.Add(sim);
				return sim;
			}
			ServerPlayer mj = SimularIc(jovem), mv = SimularIc(velho), mm = SimularIc(morto);
			AfirmarIc("(D1) CONTROLE: a simulacao do JOVEM tem 18 anos", IgualIc(mj.Ficha.Idade, 18), $"idade {mj.Ficha.Idade}");
			AfirmarIc("(D2) A SIMULACAO DO VELHO VIVO tem a idade dele (80)", IgualIc(mv.Ficha.Idade, 80), $"idade {mv.Ficha.Idade}");
			AfirmarIc("(D3) A SIMULACAO DO MORTO conta a idade como ele (50), e a velhice nao pesa nela (AgeDiv 1)",
				IgualIc(mm.Ficha.Idade, 50) && IgualIc(mm.Ficha.AgeDiv, 1), $"idade {mm.Ficha.Idade}, AgeDiv {mm.Ficha.AgeDiv:0.######}");

			// ============================================================ E) o guardiao do Majin
			GD.Print("[idadecopias] -- E) o guardiao do Majin (`ErguerOGuardiaoDoMajin`) --");
			ServerPlayer majinVelho = ForjarDonoIc("Majin Velho", "Majin", 5000, morto: false);
			ServerPlayer majinNovo = ForjarDonoIc("Majin Novo", "Majin", 30, morto: false);
			ServerPlayer majinMorto = ForjarDonoIc("Majin Morto", "Majin", 5000, morto: true);
			donos.AddRange([majinVelho, majinNovo, majinMorto]);
			ServerPlayer GuardiaoIc(ServerPlayer majin)
			{
				ServerPlayer g = ErguerOGuardiaoDoMajin(majin, jovem, majin.Zone, majin.Pos + new Vec2(ZoneCollision.TileSize * 2, 0));
				copias.Add(g);
				return g;
			}
			ServerPlayer gv = GuardiaoIc(majinVelho), gn = GuardiaoIc(majinNovo), gm = GuardiaoIc(majinMorto);
			(bool Branco, int Sobra) cabeloGv = CabeloNoPacoteIc(gv);
			AfirmarIc("(E1) O GUARDIAO DO MAJIN DE 5.000 ANOS nasce com 100 (o auge da ficha de raca vazia) nos DOIS campos, o corpo e a ficha",
				gv.Idade == 100 && IgualIc(gv.Ficha.Idade, 100),
				$"corpo {gv.Idade}, ficha {gv.Ficha.Idade}, raca da ficha '{gv.Ficha.Race}'");
			AfirmarIc("(E2) ...sem o peso da velhice (AgeDiv 1) e sem o cabelo branco no pacote",
				IgualIc(gv.Ficha.AgeDiv, 1) && cabeloGv is { Branco: false, Sobra: 0 },
				$"AgeDiv {gv.Ficha.AgeDiv:0.######}, cabelo {cabeloGv}");
			AfirmarIc("(E3) CONTROLE: o guardiao do Majin de 30 tem 30 (abaixo do auge, a idade passa como e), nos dois campos",
				gn.Idade == 30 && IgualIc(gn.Ficha.Idade, 30), $"corpo {gn.Idade}, ficha {gn.Ficha.Idade}");
			AfirmarIc("(E4) ...e o do Majin MORTO de 5.000 tambem nasce com 100, nos dois campos",
				gm.Idade == 100 && IgualIc(gm.Ficha.Idade, 100), $"corpo {gm.Idade}, ficha {gm.Ficha.Idade}");

			// ============================================================ F) o companheiro
			GD.Print("[idadecopias] -- F) o companheiro (`CriarCompanheiro`) --");
			ServerPlayer CompanheiroIc(string raca)
			{
				var c = new Jandirus.Core.Tech.Companheiro { Nome = $"Criatura {raca}", Raca = raca, Bp = 2_000 };
				ServerPlayer corpo = CriarCompanheiro(jovem, c, 0);
				copias.Add(corpo);
				return corpo;
			}
			ServerPlayer cs = CompanheiroIc("Saibaman"), ch = CompanheiroIc("Human");
			AfirmarIc("(F1) O COMPANHEIRO SAIBAMAN nasce no auge dele, 10 anos (e nao 25, dez anos alem do lifespan de 15), no corpo e na ficha",
				cs.Idade == 10 && IgualIc(cs.Ficha.Idade, 10), $"corpo {cs.Idade}, ficha {cs.Ficha.Idade}");
			AfirmarIc("(F2) ...e a idade nao pesa no poder dele (AgeDiv 1)", IgualIc(cs.Ficha.AgeDiv, 1), $"AgeDiv {cs.Ficha.AgeDiv:0.######}");
			AfirmarIc("(F3) CONTROLE: o companheiro de outra raca (Humano) nasce com 25, no corpo e na ficha, com AgeDiv 1",
				ch.Idade == 25 && IgualIc(ch.Ficha.Idade, 25) && IgualIc(ch.Ficha.AgeDiv, 1),
				$"corpo {ch.Idade}, ficha {ch.Ficha.Idade}, AgeDiv {ch.Ficha.AgeDiv:0.######}");

			// ============================================================ G) o espirito do cargo
			GD.Print("[idadecopias] -- G) o espirito do cargo (`NascerOEspirito`) --");
			string EspiritoIc(string chave, string racaEsperada)
			{
				if (Jandirus.Core.Ranks.Cargos.Get(chave) is not { } r) return $"o cargo '{chave}' nao existe";
				ServerPlayer e = NascerOEspirito(velho, r, out _);
				copias.Add(e);
				return e.Race == racaEsperada && e.Idade == 30 && IgualIc(e.Ficha.Idade, 30) ? ""
					: $"'{chave}': raca {e.Race}, corpo {e.Idade}, ficha {e.Ficha.Idade}";
			}
			string espiritoHumano = EspiritoIc("turtle", "Human");
			AfirmarIc("(G1) O ESPIRITO DE UM CARGO DA TERRA (Humano) nasce com 30 anos, no corpo e na ficha -- mesmo erguido por um velho de 80",
				espiritoHumano.Length == 0, espiritoHumano);
			string espiritoNamek = EspiritoIc("guardian", "Namekian");
			AfirmarIc("(G2) ...e o de um cargo de Namek (Namekuseijin) tambem, 30 nos dois campos",
				espiritoNamek.Length == 0, espiritoNamek);

			// ============================================================ H) o NPC sorteado
			GD.Print("[idadecopias] -- H) o NPC sorteado (`SorteioDeNpc.Sortear`) --");
			MoldeDeNpc? moldeSaibaman = _moldes?.Get("saibaman");
			if (moldeSaibaman == null || _racas == null)
				AfirmarIc("(H0) o molde 'saibaman' e o catalogo de racas existem", false, $"molde {moldeSaibaman != null}, racas {_racas != null}");
			else
			{
				var saibamen = new List<string>();
				bool todosNoAuge = true, todosInteiros = true;
				for (ulong i = 1; i <= 5; i++)
				{
					FichaSorteada s = SorteioDeNpc.Sortear(moldeSaibaman, SorteioDeNpc.SementeDe(281, "saibaman", i), _racas, _skills, "Vegeta", 0);
					s.Ficha.PowerLevel();
					todosNoAuge &= s.Raca == "Saibaman" && IgualIc(s.Ficha.Idade, 10);
					todosInteiros &= IgualIc(s.Ficha.AgeDiv, 1);
					saibamen.Add($"{s.Raca} {s.Ficha.Idade} AgeDiv {s.Ficha.AgeDiv:0.######}");
				}
				AfirmarIc("(H1) O NPC DO MOLDE SAIBAMAN nasce no auge da raca dele, 10 anos (e nao 25: dez anos alem do lifespan de 15) -- cinco sementes",
					todosNoAuge, string.Join(" | ", saibamen));
				AfirmarIc("(H2) ...e, feita a conta de poder, a idade nao pesa nele (AgeDiv 1): o BP do molde e o que bate",
					todosInteiros, string.Join(" | ", saibamen));
			}
			if (_racas == null)
				AfirmarIc("(H9) o catalogo de racas existe", false, "sem `_racas`");
			else
			{
				var moldeHumano = new MoldeDeNpc { Id = "bancada_idadecopias_humano", Nome = "Humano", Racas = ["Human"], BpMin = 1_000, BpMax = 2_000 };
				var idades = new SortedSet<double>();
				bool noPlato = true;
				for (ulong i = 1; i <= 20; i++)
				{
					FichaSorteada s = SorteioDeNpc.Sortear(moldeHumano, SorteioDeNpc.SementeDe(281, moldeHumano.Id, i), _racas, _skills, "Earth", 0);
					s.Ficha.PowerLevel();
					noPlato &= s.Raca == "Human" && s.Ficha.Idade >= 25 && s.Ficha.Idade <= 50 && IgualIc(s.Ficha.AgeDiv, 1);
					idades.Add(s.Ficha.Idade);
				}
				AfirmarIc("(H3) CONTROLE: o NPC Humano continua sorteado no plato, entre 25 e 50 (o auge), com AgeDiv 1 -- vinte sementes, idades variadas",
					noPlato && idades.Count >= 3, $"idades {string.Join(",", idades)}");
			}
		}
		catch (Exception e)
		{
			AfirmarIc("(Z1) a bancada rodou ate o fim", false, e.ToString());
		}
		finally
		{
			foreach (ServerPlayer p in copias)
				try { TirarCorpoIc(p); }
				catch (Exception e) { GD.PushWarning($"[idadecopias] nao tirei o corpo {p.Id}: {e.Message}"); }
			foreach (ServerPlayer p in donos)
				try { TirarCorpoIc(p); }
				catch (Exception e) { GD.PushWarning($"[idadecopias] nao tirei o dono {p.Id}: {e.Message}"); }
			_rodandoDasCopias = false;
			GD.Print($"[idadecopias] ================ {_okIc} OK, {_falhasIc} FALHA(S) ================");
		}
	}
}
