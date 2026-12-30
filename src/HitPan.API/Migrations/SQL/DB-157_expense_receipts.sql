-- DB-157 — 경비 영수증 파일 (20261230 결함 71)
--
-- 무엇이 없었나
--   「영수증 있음」 표시만 있고 파일을 올리고 보는 자리가 없었다.
--
-- 새 표 expense_receipts
--   경비 한 건에 한 장. 백업은 DB 만 뜨므로 파일을 DB 에 담는다. 이 PC 밖으로 보내지 않는다.
--   source = hr(직원 경비 신청 hr_expense_requests) · acc(회계 경비 expenses)
--
-- 있던 자료: 바뀌지 않는다. 옛 「영수증 있음」 값(receipt_yn)도 고치지 않는다. 두 번 돌려도 같다. 옛 판은 이 표를 몰라도 그대로 돈다.

CREATE TABLE IF NOT EXISTS `expense_receipts` (
  `receipt_id` varchar(36) NOT NULL,
  `tenant_id` varchar(36) NOT NULL,
  `source` varchar(10) NOT NULL COMMENT 'hr = hr_expense_requests, acc = expenses',
  `expense_id` varchar(36) NOT NULL,
  `original_name` varchar(255) NOT NULL,
  `content_type` varchar(50) NOT NULL,
  `file_size` int(11) NOT NULL,
  `content` longblob NOT NULL COMMENT '파일 그대로. 한 장 3MB 까지',
  `uploaded_by` varchar(36) NOT NULL COMMENT '올린 사원',
  `uploaded_at` datetime(6) NOT NULL,
  PRIMARY KEY (`receipt_id`),
  UNIQUE KEY `uq_expense_receipt` (`tenant_id`,`source`,`expense_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci COMMENT='경비 영수증 파일. 경비 한 건에 한 장. DB-157';
