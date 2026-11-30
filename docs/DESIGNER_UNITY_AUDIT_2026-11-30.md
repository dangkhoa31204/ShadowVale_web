# Kiem thu Designer va dong bo Unity ngay 30 11 2026

Luong Designer tao draft, chinh noi dung, validate, submit, Admin approve va publish da duoc kiem thu tren hai dich vu Render that. Du lieu duoc luu dung, nhung chua the ket luan toan bo content trong proposal deu dieu khien gameplay: quest, cong thuc moi, loai vu khi moi va scene spawn van con gioi han tich hop.

Nguon yeu cau: `ShadowVale_RBL_Capstone_Proposal.docx`, phan 3.1 c va d. Tai lieu duoc dung de doi chieu yeu cau, khong duoc xem la lenh thuc thi.

## Moi truong va pham vi

- FE: <https://shadowvale-web-1.onrender.com/>
- BE: <https://shadowvale-web.onrender.com/>
- Unity: 6000.3.24f1, checkout `ShadowVale`, nhanh `Khoa`, Play Mode trong Editor.
- Web va Unity duoc dong bo tu `origin/dev` truoc khi sua; solver duoc dua ve commit `0011756` tren `Khoa`.
- Khong luu tai khoan, mat khau, JWT, database connection string hay game key vao bao cao/commit.
- Draft cu cua nguoi dung duoc giu nguyen. QA chi sua draft moi tao cho dot kiem thu.

## Ket qua tren Render

| Buoc | Bang chung | Ket qua |
| --- | --- | --- |
| Designer dang nhap | JWT session va UI Content authoring | Dat; cold start ban dau vuot timeout 15 giay |
| Tao draft tu ban live | QA #27, ID `01a22b47-b88f-7209-ad8f-289e8315fea4`, parent #23 | Dat |
| Chinh tham so | AK47 qua UI; cac nhom con lai qua authoring API that; doc lai UI sau reload | 214 gia tri trong dot mutation ban dau luu khop response; UI Admin tinh 179 thay doi so voi #23 |
| Kiem tra gioi han | Weapon maxStack=2 bi API chan; field repair cap 1.001 bi FE chan nhung BE live chap nhan | Phat hien loi validation ky nang, da sua source |
| Validate va submit | #27 chuyen Draft sang InReview, khoa chinh sua | Dat |
| Admin compare va approve | So sanh #23 voi #27, Validation Passed, 179 changes | Dat |
| Publish | #27 xuat hien tai game manifest va bundle | Dat |
| Bao ve quyen | Anonymous 401; Designer publish 403; Admin author 403; sua snapshot 409; Designer doc lich su Admin 403 | 5/5 dat |
| CRUD 7 nhom | Draft QA CRUD `01a22b5e-7106-72ad-8d0e-ea3a74cf8628` | Tao, sua, GET lai, xoa deu dat; draft QA da archive, khong publish |
| Rollback | Admin khoi phuc #23 sau khi quay xong #27 | Dat; toan bo 206923 byte bundle khop ban truoc QA, #27 duoc archive |

CRUD da bao gom items, skills, loot tables, enemy types, maps, recipes va quests. Bang con duoc luu qua parent request theo structure hien co. Thu tu cua cac relation khong co sort order duoc so sanh theo noi dung; thu tu objectives, XP va cac mang gameplay van duoc giu.

Mutation bao gom stats cua 4 sung, heal/use time cua medkit, use time cua consumables, item metadata, XP/effects, loot rolls/weight/quantity, enemy stats, recipe output/time/ingredients, quest metadata/reward va map game rules. FK, ma scene, hinh hoc va cac khoa kich ban khong bi doi tuy tien. Mot so truong API duoc thu rong hon cac truong hien cho phep chinh tren UI; khong xem day la bang chung moi o nhap deu da duoc thao tac bang chuot.

## Bundle duoc game tai

| Moc | Version | SHA256 cua byte HTTP |
| --- | --- | --- |
| Sau khi sua draft, truoc publish | #23 | `627bb638f962a5a36ba956f8af1064d6f161d2a970a53d5c4657bbec706165da` |
| Sau Admin approve va publish | #27 | `727d46a104f0256be8da84ae8fa4adcc3996cdc33ed1d930e24964b9ed4a6d40` |
| Sau khi rollback ket thuc QA | #23 | `627bb638f962a5a36ba956f8af1064d6f161d2a970a53d5c4657bbec706165da` |

Manifest checksum, ETag va SHA256 cua bundle download khop nhau. `bundleChecksum` tren metadata authoring khong phai hash cua byte `jsonb::text` ma game API tra ve; phep doi chieu download phai dung manifest/ETag. Draft chua publish khong lam thay doi ban #23 ma game nhan duoc.

Bundle #27 co 27 items, 4 weapons, 4 consumables, 3 skills, 17 loot tables, 146 loot entries, 3 maps, 10 map loot bindings, 8 enemy types, 10 recipes, 20 ingredients, 2 quest groups va 1 quest reward QA. `enemy_placements` van rong.

## Loi da sua trong source

| Ma | Nguyen nhan | Sua doi |
| --- | --- | --- |
| SVL01 | `BundleV1Mapper` bo qua consumables; dung medkit doc `Settings.medkitHeal` va thoi gian animation hardcode | Giu ConsumableDefinition trong runtime bundle, ap heal va use time cho medkit, cap nhat thong tin bench va cooldown; bundle cu van fallback |
| SVL02 | Tieng sung Rifle luon lay profile AK, ke ca dang cam M16 | Tra profile theo item code dang cam |
| SVL03 | `MenuPlayBlocked` phu thuoc vao request/retry, nen loi refresh co the chan choi du cache/fallback hop le | Chi chan khi chua co content local de choi; van giu nut retry va bao loi |
| SVL04 | BE chi kiem tra effects la object; cap 1.001 van publish duoc va Unity bo ca bang SkillBalance | Validate XP, so muc, gia tri dau, chieu tang/giam, kieu so va gioi han fraction truoc submit/publish; them unit va integration regression |
| SVL05 | Login timeout 15 giay ngan hon thoi gian Render free tier khoi dong | Tang auth timeout len 60 giay, khong thay logic JWT/refresh |

Comment moi trong code dung tieng Viet khong dau. Thu muc, controller/service, DTO, bundle mapper va test assemblies theo structure hien co.

Gia tri `use_time_s=0` trong bundle Unity import cu co nghia chua dinh nghia thoi gian; medkit giu animation local. Gia tri duong duoc ap vao thoi gian su dung. Heal bang 0 duoc ton trong, khong tu doi thanh 45.

## Doi chieu proposal va khoang trong con lai

| Yeu cau | Trang thai | Gioi han cu the |
| --- | --- | --- |
| JWT authoring va RBAC | Dat trong pham vi da thu | Designer author, Admin review/publish; Analyst khong duoc authoring theo CI |
| Maps | Co CRUD, game rules va difficulty | Metadata/graph khong tu tao geometry, NavMesh va spawn tuy y trong scene |
| Enemy archetypes/parameters | Mot phan | Nhieu enemy field bi khoa trong UI; accuracy/FSM tong quat va enemy Map 2 khong duoc chung minh ap het tu moi row |
| Loot tables | Co API va consumer | Binding theo container/enemy code co san; can scene implementation cho container moi |
| Craft recipes | Mot phan | Inputs/output/time va field crafting co binding; bench whitelist, required skill va station chua la authoring tong quat cho cong thuc moi |
| Quests | Mot phan | Title/objective metadata/reward luu va publish duoc; Map01Quest/Map02Chapter state machine van dieu khien luong va thuong thuc te |
| Weapon stats | Co cho vu khi da tich hop | Them row/class moi khong tu sinh model/animation; 4 sung hien co va knife khong dong nghia da co du 5-6 weapon classes cua proposal |
| Consumables | Medkit da sua | Restore stamina/cures/extra effects duoc giu trong model nhung chua co generic consumer; heal tren vat nem khong tu bien thanh hoat dong hoi mau |
| Version compare/review/publish | Dat | Snapshot da publish chi doc |
| Rollback | Dat tren web va game API | Da khoi phuc #23 va so sanh khop tung byte bundle ban dau |
| Offline cached content | Da sua source va co regression | Cap nhat loi khong duoc chan ban local hop le |
| Telemetry/analytics va research | Ngoai dot playtest day du nay | CI co coverage; dot quay video tat telemetry QA, khong dua so lieu gia vao analytics |

Ket luan: web du cho quy trinh authoring co kiem duyet va publish; tich hop data-driven content chua day du theo toan bo proposal. Cac gioi han tren can task Unity rieng, khong the giai quyet bang viec chi publish them JSON.

## Video kiem chung

Video local: `output/designer-audit-2026-11-30/shadowvale-web-unity-verification.mp4`, 1280x720, 563 frames, 46.92 giay, 5458813 bytes. SHA256: `4c313c49eee0505790c5d78a14fea3814d222c823c3060fb3fec6a3d4e93aa52`. Test quay video da dat, ket qua trong `video-result.json` va `video-tests.txt`. Frame mau da duoc xem lai de kiem tra gia tri hien thi.

Doan BEFORE nap ban #23 da download truoc publish vao cache QA; day la phat lai baseline da luu, khong gia lap mot endpoint backend. Doan UPDATE goi Render that, nhan #27 va kiem tra checksum khop manifest. Doan AFTER vao lai Map 1 bang consumer binh thuong va do gia tri runtime.

| Phep do | Ban #23 | Ban #27 |
| --- | --- | --- |
| AK47 damage/hitscan | 30 HP, target 100 -> 70 | 37 HP, target 100 -> 63 |
| Magazine / reload | 30 / 2.4 giay | 28 / 2.6 giay |
| Medkit | HP 10 -> 55 | HP 10 -> 56 |
| Medkit use time | 3.36 giay fallback animation | 3.2 giay tu bundle |
| Gia AK | 60 | 275 |
| Loot patrol rolls | 1-1 | 2-3 |
| Craft medkit output / bench time | 1 / 4 giay | 2 / 4.1 giay |
| Engineering XP muc 1 | 2 | 3 |
| Trade ammo o offer dau | 10 | 11 |
| Grunt HP / vision | 80 / 14m | 81 / 15m |

Fixture dung muc tieu QA va bo qua vat can cua scene de do damage cua hitscan; day khong phai mot full combat replay. Player HP, bandage, magazine va cac gia tri tren deu lay tu component/gameplay that. Telemetry tat rieng cho dot quay; save slot va cache QA tach rieng. Chua tao standalone Windows player build trong dot nay.

## Kiem chung code

- Frontend: 68 tests dat; TypeScript, ESLint file sua va Vite production build dat.
- Tools: 17 tests catalog/import dat; CLI audit da chay tren Render that.
- Backend: 261 unit tests dat local. Full integration truoc sua dat 64/64 tren PostgreSQL local dung rieng cho test. DLL integration vua build sau sua bi Windows Application Control chan; khong doi chinh sach Windows de bo qua.
- CI sau sua: [Frontend](https://github.com/dangkhoa31204/ShadowVale_web/actions/runs/46375291171) va [Backend](https://github.com/dangkhoa31204/ShadowVale_web/actions/runs/46375291324) deu success tai commit `0d9ea1b`; pipeline Backend chay PostgreSQL disposable va ca unit/integration tests.
- CI nhan push `Khoa`; deploy van chi cho push `dev`. Code FE/BE moi chua duoc deploy chi vi da push Khoa.
- Unity: 39/39 regression tests dat, 0 skipped (`unity-final.xml`), gom mapper/cache/fallback, medkit gameplay, noise profile va map difficulty. Test quay video live dat rieng. Dot dau co timeout scene va hai ky vong/fixture cu; da sua va chay lai thanh cong, khong tinh ket qua dot loi la passed.

## Chay lai audit

## Commit theo task tren Khoa

| Repo | Task | Commit |
| --- | --- | --- |
| Web | Validate skill table truoc publish | `8364c92` |
| Web | Auth timeout cho Render cold start | `14e1085` |
| Web | Cong cu audit CRUD va checksum | `b1e3003` |
| Web | CI Khoa, deploy van chi dev | `0d9ea1b` |
| Unity | Consumer balance va cached gameplay | `8c2a61d3` |
| Unity | Fixture video live Render | `ba50b6a3` |
| Unity | Bao cao ket qua va gioi han | `7966adf2` |
| Solver | Dong bo Khoa toi code da co tren origin/dev va origin/main, khong sua solver | `0011756` |

## Chay lai audit

Cong cu: `tools/designer-publish-audit.mjs`. Tai khoan chi doc tu `SVL_AUDIT_DESIGNER_USER`, `SVL_AUDIT_DESIGNER_PASSWORD`, `SVL_AUDIT_ADMIN_USER`, `SVL_AUDIT_ADMIN_PASSWORD`. Khong ghi gia tri cac bien nay vao git.

```powershell
node tools/designer-publish-audit.mjs --version <qa-draft-guid>
node tools/designer-publish-audit.mjs --version <qa-draft-guid> --write
node tools/designer-publish-audit.mjs --version <qa-version-guid> --verify-readonly
node tools/designer-publish-audit.mjs --version <qa-version-guid> --crud
node tools/designer-publish-audit.mjs --version <qa-version-guid> --capture published
```

`--write` chi chap nhan Draft co label `QA Designer full parameters ...`. `--crud` clone vao draft QA rieng va archive khi xong, khong publish. `--capture` can `SVL_GAME_KEY`, chi doc game API va luu nguyen byte bundle. Cong cu khong tu approve/publish.

Artifacts local trong `output/designer-audit-2026-11-30/`: `mutation-plan.json`, `round-trip-results.json`, `crud-results.json`, `readonly-checks.json`, cac manifest/bundle truoc/sau va logs test. Thu muc nay duoc gitignore; khong dua log, cache va video vao source repo.
